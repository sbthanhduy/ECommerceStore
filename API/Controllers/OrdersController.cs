using API.DTOs;
using API.Extensions;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Authorize]
public class OrdersController(ICartService cartService, IPaymentService paymentService,
    IOrderFulfilmentService fulfilment, IUnitOfWork unit) : BaseApiController
{
    /// <summary>
    /// Saves the order before the customer is charged. The Stripe webhook marks it as paid.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<OrderDto>> CreateOrder(CreateOrderDto orderDto)
    {
        var email = User.GetEmail();

        var cart = await cartService.GetCartAsync(orderDto.CartId);

        if (cart == null) return BadRequest("Cart not found");

        if (cart.PaymentIntentId == null) return BadRequest("No payment intent for this order");

        var deliveryMethod = await unit.Repository<DeliveryMethod>().GetByIdAsync(orderDto.DeliveryMethodId);

        if (deliveryMethod == null) return BadRequest("No delivery method selected");

        // A declined card leaves an unpaid order behind, which the next attempt reuses
        var order = await unit.Repository<Order>()
            .GetEntityWithSpec(new OrderSpecification(cart.PaymentIntentId, true));

        if (order != null && order.BuyerEmail != email) return BadRequest("Problem with your cart");

        if (order != null && order.Status is not (OrderStatus.Pending or OrderStatus.PaymentFailed))
            return BadRequest("This order is already closed, please start a new checkout");

        var paymentIntentId = cart.PaymentIntentId;

        cart.DeliveryMethodId = deliveryMethod.Id;
        cart.Country = orderDto.ShippingAddress.Country;
        await cartService.SetCartAsync(cart);

        var pricedCart = await paymentService.CreateOrUpdatePaymentIntent(cart.Id);

        if (pricedCart == null) return BadRequest("Cart not found");

        // The old payment was already completed or canceled. Don't let this checkout charge again.
        if (pricedCart.Cart.PaymentIntentId != paymentIntentId)
            return BadRequest("Your payment session has ended, please check your orders before trying again");

        if (order == null)
        {
            order = new Order { BuyerEmail = email, PaymentIntentId = paymentIntentId };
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
        order.TaxName = pricedCart.Tax.Name;
        order.TaxPercent = pricedCart.Tax.RatePercent;
        order.TaxAmount = CartTotals.FromCents(pricedCart.Totals.Tax);
        order.TaxIncluded = pricedCart.Totals.TaxIncluded;

        if (await unit.Complete())
        {
            return order.ToDto();
        }

        return BadRequest("Problem creating order");
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> GetOrdersForUser()
    {
        var spec = new OrderSpecification(User.GetEmail());

        var orders = await unit.Repository<Order>().ListAsync(spec);

        var ordersToReturn = orders.Select(o => o.ToDto()).ToList();

        return Ok(ordersToReturn);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDto>> GetOrderById(int id)
    {
        var spec = new OrderSpecification(User.GetEmail(), id);

        var order = await unit.Repository<Order>().GetEntityWithSpec(spec);

        if (order == null) return NotFound();

        return order.ToDto();
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<OrderDto>> CancelOrder(int id)
    {
        var order = await fulfilment.CancelAsync(id, User.GetEmail());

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
