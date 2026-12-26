using Core.Entities;
using Core.Pricing;

namespace Core.Interfaces;

public interface IPaymentService
{
    /// <summary>
    /// Re-prices the cart from the database and makes the Stripe payment intent match.
    /// Returns null if the cart does not exist.
    /// </summary>
    Task<PricedCart?> CreateOrUpdatePaymentIntent(string cartId);
    Task<string> RefundPayment(string paymentIntentId);
}

public record PricedCart(ShoppingCart Cart, CartTotals Totals);
