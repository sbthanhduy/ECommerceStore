using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

public class OrderFulfilmentService(IUnitOfWork unit, IPaymentService paymentService, StoreEmails emails,
    IResponseCacheService cacheService, ILogger<OrderFulfilmentService> logger) : IOrderFulfilmentService
{
    public async Task<Order?> ShipAsync(int orderId, string carrier, string trackingNumber)
    {
        var order = await GetOrderAsync(orderId);
        if (order == null) return null;

        if (order.Status != OrderStatus.PaymentReceived)
            throw new BusinessRuleException("Only paid orders that haven't been shipped can be shipped");

        order.Status = OrderStatus.Shipped;
        order.Carrier = carrier;
        order.TrackingNumber = trackingNumber;
        order.ShippedAt = DateTime.UtcNow;
        Queue(emails.OrderShipped(order));

        await unit.Complete();
        return order;
    }

    public async Task<Order?> MarkDeliveredAsync(int orderId)
    {
        var order = await GetOrderAsync(orderId);
        if (order == null) return null;

        if (order.Status != OrderStatus.Shipped)
            throw new BusinessRuleException("Only shipped orders can be marked as delivered");

        order.Status = OrderStatus.Delivered;
        order.DeliveredAt = DateTime.UtcNow;

        await unit.Complete();
        return order;
    }

    public async Task<Order?> RefundAsync(int orderId, decimal? amount, bool restock)
    {
        var order = await GetOrderAsync(orderId);
        if (order == null) return null;

        if (order.Status is not (OrderStatus.PaymentReceived or OrderStatus.PaymentMismatch
            or OrderStatus.Shipped or OrderStatus.Delivered))
            throw new BusinessRuleException("This order can't be refunded");

        // The customer paid something else than the order total, so only "give it all back" is safe
        var isMismatch = order.Status == OrderStatus.PaymentMismatch;
        if (isMismatch && amount != null)
            throw new BusinessRuleException("This payment doesn't match the order, it can only be refunded in full");

        var remaining = order.GetTotal() - order.RefundedAmount;
        var refund = amount == null ? remaining : CartTotals.FromCents(CartTotals.ToCents(amount.Value));

        if (refund <= 0 || refund > remaining)
            throw new BusinessRuleException($"The refund must be between $0.01 and ${remaining:0.00}");

        await paymentService.RefundPayment(order.PaymentIntentId,
            isMismatch ? null : CartTotals.ToCents(refund), RefundKey(order, refund));

        order.RefundedAmount += refund;

        var restocked = false;
        if (refund == remaining)
        {
            order.Status = OrderStatus.Refunded;

            // Stock was never taken for a mismatched payment
            if (restock && !isMismatch)
            {
                await ChangeStockAsync(order, 1);
                restocked = true;
            }
        }

        Queue(emails.OrderRefunded(order, refund));

        await unit.Complete();
        if (restocked) await ClearProductCacheAsync();
        return order;
    }

    public async Task<Order?> CancelAsync(int orderId, string buyerEmail)
    {
        var order = await unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(buyerEmail, orderId));
        if (order == null) return null;

        switch (order.Status)
        {
            case OrderStatus.Pending or OrderStatus.PaymentFailed:
                if (!await paymentService.CancelPayment(order.PaymentIntentId))
                    throw new BusinessRuleException("Your payment is being processed, please try again in a minute");

                order.Status = OrderStatus.Cancelled;
                await unit.Complete();
                return order;

            case OrderStatus.PaymentReceived:
                await CancelPaidOrderAsync(order);
                return order;

            default:
                throw new BusinessRuleException("This order can no longer be cancelled");
        }
    }

    private async Task CancelPaidOrderAsync(Order order)
    {
        var refund = order.GetTotal() - order.RefundedAmount;

        // Save the cancellation before refunding. Status is a concurrency token, so if the order
        // is being shipped at this moment one of the two fails, and no shipped order is refunded.
        order.Status = OrderStatus.Cancelled;
        await ChangeStockAsync(order, 1);
        await unit.Complete();

        try
        {
            await paymentService.RefundPayment(order.PaymentIntentId, CartTotals.ToCents(refund),
                RefundKey(order, refund));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Refund failed, order {OrderId} is not cancelled", order.Id);
            order.Status = OrderStatus.PaymentReceived;
            await ChangeStockAsync(order, -1);
            await unit.Complete();
            throw new BusinessRuleException("The refund failed, so your order was not cancelled. Please try again later");
        }

        order.RefundedAmount += refund;
        Queue(emails.OrderCancelled(order, refund));
        await unit.Complete();
        await ClearProductCacheAsync();
    }

    // Repeating a refund (double click, retry after a crash) gives the same key, and Stripe then
    // returns the first refund instead of paying out twice
    private static string RefundKey(Order order, decimal amount) =>
        $"refund-{order.PaymentIntentId}-{CartTotals.ToCents(order.RefundedAmount)}-{CartTotals.ToCents(amount)}";

    private async Task ChangeStockAsync(Order order, int direction)
    {
        foreach (var item in order.OrderItems)
        {
            var product = await unit.Repository<Product>().GetByIdAsync(item.ItemOrdered.ProductId);

            product?.ChangeStock(item.ItemOrdered.VariantId, direction * item.Quantity);
        }
    }

    // The change is already saved; a cache problem only means old stock numbers for a few minutes
    private async Task ClearProductCacheAsync()
    {
        try
        {
            await cacheService.RemoveCacheByPattern("api/products");
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Product cache not cleared");
        }
    }

    private void Queue(OutboxEmail email) => unit.Repository<OutboxEmail>().Add(email);

    private Task<Order?> GetOrderAsync(int id) =>
        unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(id));
}
