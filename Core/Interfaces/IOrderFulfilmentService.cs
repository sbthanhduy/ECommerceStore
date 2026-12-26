using Core.Entities.OrderAggregate;

namespace Core.Interfaces;

/// <summary>What happens to an order after checkout. Methods return null if the order does not exist.</summary>
public interface IOrderFulfilmentService
{
    Task<Order?> ShipAsync(int orderId, string carrier, string trackingNumber);
    Task<Order?> MarkDeliveredAsync(int orderId);

    /// <param name="amount">Amount in dollars, or null for everything not refunded yet.</param>
    /// <param name="restock">Put the items back in stock. Only applies to a full refund.</param>
    Task<Order?> RefundAsync(int orderId, decimal? amount, bool restock);

    /// <summary>Cancels a customer's own order before it ships, and refunds it if it was paid.</summary>
    Task<Order?> CancelAsync(int orderId, string buyerEmail);

    /// <summary>Cancels an order that wasn't paid in time. Does nothing if it was.</summary>
    Task CancelExpiredAsync(int orderId);
}
