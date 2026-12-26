using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

public class OrderFulfilmentService(IUnitOfWork unit, IPaymentService paymentService, IStockService stock,
    StoreEmails emails, ILogger<OrderFulfilmentService> logger) : IOrderFulfilmentService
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

        Queue(emails.OrderRefunded(order, refund));

        if (refund < remaining)
        {
            await unit.Complete();
            return order;
        }

        order.Status = OrderStatus.Refunded;

        // An order with a mismatched payment never left the warehouse
        if (restock || isMismatch) await SaveAndReturnStockAsync(order);
        else await unit.Complete();

        return order;
    }

    public async Task<Order?> CancelAsync(int orderId, string buyerEmail)
    {
        var order = await unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(buyerEmail, orderId));
        if (order == null) return null;

        switch (order.Status)
        {
            case OrderStatus.Pending or OrderStatus.PaymentFailed:
                if (!await CancelUnpaidOrderAsync(order))
                    throw new BusinessRuleException("Your payment is being processed, please try again in a minute");

                return order;

            case OrderStatus.PaymentReceived:
                await CancelPaidOrderAsync(order);
                return order;

            default:
                throw new BusinessRuleException("This order can no longer be cancelled");
        }
    }

    public async Task CancelExpiredAsync(int orderId)
    {
        var order = await GetOrderAsync(orderId);

        if (order is not { Status: OrderStatus.Pending or OrderStatus.PaymentFailed } ||
            order.PayBefore == null || order.PayBefore > DateTime.UtcNow) return;

        if (await CancelUnpaidOrderAsync(order)) return;

        // Paid at the last moment. Stripe will tell us, and until then the items stay reserved.
        order.PayBefore = DateTime.UtcNow.AddHours(1);
        await unit.Complete();
    }

    // The payment is stopped at Stripe first, so nobody can still pay for items that are back in stock
    private async Task<bool> CancelUnpaidOrderAsync(Order order)
    {
        if (!await paymentService.CancelPayment(order.PaymentIntentId)) return false;

        order.Status = OrderStatus.Cancelled;
        order.PayBefore = null;
        await SaveAndReturnStockAsync(order);
        return true;
    }

    private async Task CancelPaidOrderAsync(Order order)
    {
        var refund = order.GetTotal() - order.RefundedAmount;

        // Save the cancellation before refunding. Status is a concurrency token, so if the order
        // is being shipped at this moment one of the two fails, and no shipped order is refunded.
        order.Status = OrderStatus.Cancelled;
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
            await unit.Complete();
            throw new BusinessRuleException("The refund failed, so your order was not cancelled. Please try again later");
        }

        order.RefundedAmount += refund;
        Queue(emails.OrderCancelled(order, refund));
        await SaveAndReturnStockAsync(order);
    }

    // Repeating a refund (double click, retry after a crash) gives the same key, and Stripe then
    // returns the first refund instead of paying out twice
    private static string RefundKey(Order order, decimal amount) =>
        $"refund-{order.PaymentIntentId}-{CartTotals.ToCents(order.RefundedAmount)}-{CartTotals.ToCents(amount)}";

    private async Task SaveAndReturnStockAsync(Order order)
    {
        if (!order.StockReserved)
        {
            await unit.Complete();
            return;
        }

        order.StockReserved = false;
        await unit.Complete(() => stock.ReturnAsync(order.OrderItems));
    }

    private void Queue(OutboxEmail email) => unit.Repository<OutboxEmail>().Add(email);

    private Task<Order?> GetOrderAsync(int id) =>
        unit.Repository<Order>().GetEntityWithSpec(new OrderSpecification(id));
}
