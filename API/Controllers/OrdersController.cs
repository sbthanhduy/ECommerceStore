using API.DTOs;
using API.Extensions;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Infrastructure.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace API.Controllers;

[Authorize]
public class OrdersController(ICartService cartService, IPaymentService paymentService,
    IOrderFulfilmentService fulfilment, IStockService stock, ISaleLimitService saleLimits, IUnitOfWork unit,
    IOptions<CheckoutSettings> settings) : BaseApiController
{
    /// <summary>
    /// Saves the order and reserves its items before the customer is charged. The Stripe webhook marks it as paid.
    /// If that doesn't happen in time, ExpiredOrdersService cancels the order.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<OrderDto>> CreateOrder(CreateOrderDto orderDto)
    {
        var buyerId = User.GetId();

        var cart = await cartService.GetCartAsync(orderDto.CartId);

        if (cart == null) return BadRequest("Cart not found");

        if (cart.PaymentIntentId == null) return BadRequest("No payment intent for this order");

        var deliveryMethod = await unit.Repository<DeliveryMethod>().GetByIdAsync(orderDto.DeliveryMethodId);

        if (deliveryMethod == null) return BadRequest("No delivery method selected");

        // A declined card leaves an unpaid order behind, which the next attempt reuses
        var order = await unit.Repository<Order>()
            .GetEntityWithSpec(new OrderSpecification(cart.PaymentIntentId, true));

        if (order != null && order.BuyerId != buyerId) return BadRequest("Problem with your cart");

        if (order != null && order.Status is not (OrderStatus.Pending or OrderStatus.PaymentFailed))
            return BadRequest("This order is already closed, please start a new checkout");

        var paymentIntentId = cart.PaymentIntentId;

        cart.DeliveryMethodId = deliveryMethod.Id;
        cart.Country = orderDto.ShippingAddress.Country;
        await cartService.SetCartAsync(cart);

        var pricedCart = await paymentService.CreateOrUpdatePaymentIntent(cart.Id, buyerId);

        if (pricedCart == null) return BadRequest("Cart not found");

        // The old payment was already completed or canceled. Don't let this checkout charge again.
        if (pricedCart.Cart.PaymentIntentId != paymentIntentId)
            return BadRequest("Your payment session has ended, please check your orders before trying again");

        var alreadyReserved = order is { StockReserved: true } ? order.OrderItems.ToList() : [];

        if (order == null)
        {
            order = new Order { BuyerId = buyerId, BuyerEmail = User.GetEmail(), PaymentIntentId = paymentIntentId };
            unit.Repository<Order>().Add(order);
        }
        else
        {
            foreach (var item in order.OrderItems.ToList()) unit.Repository<OrderItem>().Remove(item);
        }

        order.OrderDate = DateTime.UtcNow;
        order.Status = OrderStatus.Pending;
        order.OrderItems = pricedCart.Cart.Items.Select(ToOrderItem).ToList();
        order.DeliveryMethod = deliveryMethod;
        order.ShippingAddress = orderDto.ShippingAddress;
        order.PaymentSummary = orderDto.PaymentSummary;
        order.Subtotal = CartTotals.FromCents(pricedCart.Totals.Subtotal);
        order.Discount = CartTotals.FromCents(pricedCart.Totals.Discount);
        order.ShippingPrice = CartTotals.FromCents(pricedCart.Totals.Shipping);
        order.Currency = StoreCurrency.Code;
        order.TaxName = pricedCart.Tax.Name;
        order.TaxPercent = pricedCart.Tax.RatePercent;
        order.TaxAmount = CartTotals.FromCents(pricedCart.Totals.Tax);
        order.TaxIncluded = pricedCart.Totals.TaxIncluded;

        order.StockReserved = true;
        // Not extended by another attempt, otherwise someone could keep items reserved forever
        order.PayBefore ??= DateTime.UtcNow.AddMinutes(settings.Value.ReservationMinutes);

        await unit.Complete(async () =>
        {
            await stock.TakeAsync(order.OrderItems, insteadOf: alreadyReserved);
            // Again, and after taking the stock: that makes other orders for the same product wait, so a
            // customer can't pass the limit by ordering in two tabs at the same moment
            await saleLimits.CheckAsync(buyerId, paymentIntentId, pricedCart.Cart.Items);
        });

        return order.ToDto();
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetOrdersForUser()
    {
        var spec = new OrderSpecification(User.GetId());

        var orders = await unit.Repository<Order>().ListAsync(spec);

        var ordersToReturn = orders.Select(o => o.ToDto()).ToList();

        return Ok(ordersToReturn);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrderById(int id)
    {
        var spec = new OrderSpecification(User.GetId(), id);

        var order = await unit.Repository<Order>().GetEntityWithSpec(spec);

        if (order == null) return NotFound();

        return order.ToDto();
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderDto>> CancelOrder(int id)
    {
        var order = await fulfilment.CancelAsync(id, User.GetId());

        if (order == null) return NotFound();

        return order.ToDto();
    }

    private static OrderItem ToOrderItem(CartItem item)
    {
        return new OrderItem
        {
            ItemOrdered = new ProductItemOrdered
            {
                ProductId = item.ProductId,
                VariantId = item.VariantId,
                VariantName = item.VariantName,
                ProductName = item.ProductName,
                PictureUrl = item.PictureUrl
            },
            Price = item.Price,
            Quantity = item.Quantity
        };
    }
}
