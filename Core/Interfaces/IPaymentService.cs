using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Pricing;

namespace Core.Interfaces;

public interface IPaymentService
{
    /// <summary>
    /// Re-prices the cart from the database and makes the Stripe payment intent match.
    /// Returns null if the cart does not exist.
    /// </summary>
    Task<PricedCart?> CreateOrUpdatePaymentIntent(string cartId, string buyerEmail);

    /// <param name="amountInCents">Null refunds everything that is left of the payment.</param>
    /// <param name="idempotencyKey">Repeating a call with the same key never refunds twice.</param>
    Task RefundPayment(string paymentIntentId, long? amountInCents, string idempotencyKey);

    /// <summary>The card a payment was made with, null if it wasn't paid by card.</summary>
    Task<PaymentSummary?> GetCard(string chargeId);

    /// <summary>Makes sure the payment can no longer be completed. False if it already went through.</summary>
    Task<bool> CancelPayment(string paymentIntentId);
}

public record PricedCart(ShoppingCart Cart, CartTotals Totals, CountryTax Tax);
