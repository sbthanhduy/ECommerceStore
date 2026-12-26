using API.Extensions;
using API.SignalR;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Stripe;

namespace API.Controllers;

public class PaymentsController(IPaymentService paymentService, ICartService cartService,
    IUnitOfWork unit, StoreEmails emails, IStockService stock, ILogger<PaymentsController> logger,
    IConfiguration config, IHubContext<NotificationHub> hubContext) : BaseApiController
{
    private readonly string _whSecret = config["StripeSettings:WhSecret"]!;

    [Authorize]
    [HttpPost("{cartId}")]
    public async Task<ActionResult<ShoppingCart>> CreateOrUpdatePaymentIntent(string cartId)
    {
        var pricedCart = await paymentService.CreateOrUpdatePaymentIntent(cartId, User.GetId());

        if (pricedCart == null) return BadRequest("Problem with your cart");

        return Ok(pricedCart.Cart);
    }

    [HttpGet("delivery-methods")]
    public async Task<ActionResult<IReadOnlyList<DeliveryMethod>>> GetDeliveryMethods()
    {
        return Ok(await unit.Repository<DeliveryMethod>().ListAllAsync());
    }

    [HttpPost("webhook")]
    public async Task<IActionResult> StripeWebhook()
    {
        var json = await new StreamReader(Request.Body).ReadToEndAsync();

        Event stripeEvent;

        try
        {
            stripeEvent = EventUtility.ConstructEvent(json, Request.Headers["Stripe-Signature"], _whSecret);
        }
        catch (StripeException ex)
        {
            logger.LogError(ex, "Rejected a Stripe webhook call");
            return BadRequest("Invalid webhook call");
        }

        // Anything thrown below becomes an error response, which makes Stripe deliver the event again.
        // Event types we don't use are acknowledged, otherwise Stripe disables the endpoint.
        if (stripeEvent.Data.Object is PaymentIntent intent)
        {
            switch (stripeEvent.Type)
            {
                case Events.PaymentIntentSucceeded:
                    await HandlePaymentSucceeded(intent);
                    break;
                case Events.PaymentIntentPaymentFailed:
                    await HandlePaymentFailed(intent);
                    break;
            }
        }

        return Ok();
    }

    private async Task HandlePaymentSucceeded(PaymentIntent intent)
    {
        var order = await unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(intent.Id, true));

        if (order == null)
        {
            logger.LogError("Payment {PaymentIntentId} succeeded but has no order", intent.Id);
            return;
        }

        // Stripe can deliver the same event more than once
        if (order.Status is not (OrderStatus.Pending or OrderStatus.PaymentFailed)) return;

        if (CartTotals.ToCents(order.GetTotal()) == intent.Amount)
        {
            order.Status = OrderStatus.PaymentReceived;
            order.PaymentSummary ??= await FindCard(intent);
            unit.Repository<OutboxEmail>().Add(emails.OrderConfirmation(order));
        }
        else
        {
            order.Status = OrderStatus.PaymentMismatch;
            logger.LogError("Order {OrderId} total does not match payment {PaymentIntentId}", order.Id, intent.Id);
        }

        order.PayBefore = null;

        if (order.StockReserved || order.Status != OrderStatus.PaymentReceived)
        {
            await unit.Complete();
        }
        else
        {
            // Ordered before stock was reserved at checkout
            order.StockReserved = true;
            await unit.Complete(() => stock.TakePaidAsync(order.OrderItems));
        }

        await CleanUpAfterPayment(order, intent);
    }

    private async Task HandlePaymentFailed(PaymentIntent intent)
    {
        var order = await unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(intent.Id, true));

        // Events can arrive out of order, so never overwrite a paid order
        if (order is not { Status: OrderStatus.Pending }) return;

        order.Status = OrderStatus.PaymentFailed;

        await unit.Complete();
    }

    // Only shown to the customer, so it must not stop a paid order from being recorded
    private async Task<PaymentSummary?> FindCard(PaymentIntent intent)
    {
        if (string.IsNullOrEmpty(intent.LatestChargeId)) return null;

        try
        {
            return await paymentService.GetCard(intent.LatestChargeId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the card of payment {PaymentIntentId}", intent.Id);
            return null;
        }
    }

    // The payment is already recorded, so a failure here must not make Stripe retry
    private async Task CleanUpAfterPayment(Order order, PaymentIntent intent)
    {
        try
        {
            if (order.BuyerId != null)
            {
                await hubContext.Clients.Group(NotificationHub.GroupFor(order.BuyerId))
                    .SendAsync("OrderCompleteNotification", order.ToDto());
            }

            if (intent.Metadata != null &&
                intent.Metadata.TryGetValue(PaymentService.CartIdMetadataKey, out var cartId))
            {
                await cartService.DeleteCartAsync(cartId);
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Follow-up work failed for paid order {OrderId}", order.Id);
        }
    }
}
