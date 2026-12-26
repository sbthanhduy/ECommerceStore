using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

/// <summary>Every test starts with a paid order of 2 boots: 39.98 + 5.99 delivery = 45.97.</summary>
public sealed class FulfilmentTests : IAsyncLifetime
{
    private readonly StoreFixture _store = new();

    public async Task InitializeAsync()
    {
        await _store.PutCart(StoreFixture.Item(1, 2));
        await _store.StartCheckout();
        await _store.PlaceOrder();
        await _store.SendWebhook("payment_intent.succeeded");
    }

    public Task DisposeAsync()
    {
        _store.Dispose();
        return Task.CompletedTask;
    }

    private async Task<Order> Order() => (await _store.Orders()).Single();

    private async Task Do(Func<Infrastructure.Services.OrderFulfilmentService, Task> action)
    {
        await using var db = _store.Db();
        await action(_store.Fulfilment(db));
    }

    [Fact]
    public async Task Order_is_shipped_then_delivered()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.MarkDeliveredAsync(1)));

        await Do(x => x.ShipAsync(1, "UPS", "<b>1Z</b>"));
        await Do(x => x.MarkDeliveredAsync(1));

        var order = await Order();
        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.Equal(DateTimeKind.Utc, order.ShippedAt!.Value.Kind);
        Assert.Contains("&lt;b&gt;1Z&lt;/b&gt;", (await _store.Outbox())[^1].HtmlBody, StringComparison.Ordinal);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.CancelAsync(1, _store.BuyerId())));
    }

    [Fact]
    public async Task Partial_refunds_add_up_and_cannot_exceed_the_total()
    {
        await Do(x => x.RefundAsync(1, 10m, true));
        Assert.Equal((OrderStatus.PaymentReceived, 10m), ((await Order()).Status, (await Order()).RefundedAmount));
        Assert.Equal(8, await _store.Stock(1));

        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.RefundAsync(1, 35.98m, true)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.RefundAsync(1, -5m, true)));

        await Do(x => x.RefundAsync(1, null, true));
        Assert.Equal((OrderStatus.Refunded, 45.97m), ((await Order()).Status, (await Order()).RefundedAmount));
        Assert.Equal(10, await _store.Stock(1));
        Assert.Equal(["1000", "3597"], _store.Stripe.Refunds.Values);
    }

    [Fact]
    public async Task Double_clicked_refund_is_paid_out_once()
    {
        await using var first = _store.Db();
        await using var second = _store.Db();
        await first.Orders.Include(x => x.OrderItems).Include(x => x.DeliveryMethod).LoadAsync();
        await second.Orders.Include(x => x.OrderItems).Include(x => x.DeliveryMethod).LoadAsync();

        await _store.Fulfilment(first).RefundAsync(1, 10m, false);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => _store.Fulfilment(second).RefundAsync(1, 10m, false));

        Assert.Single(_store.Stripe.Refunds);
        Assert.Equal(10m, (await Order()).RefundedAmount);
    }

    [Fact]
    public async Task Customer_cancels_a_paid_order_and_gets_the_money_back()
    {
        await using (var db = _store.Db())
        {
            Assert.Null(await _store.Fulfilment(db).CancelAsync(1, _store.BuyerId("other@test.com")));
        }

        await Do(x => x.CancelAsync(1, _store.BuyerId()));

        Assert.Equal(OrderStatus.Cancelled, (await Order()).Status);
        Assert.Equal(10, await _store.Stock(1));
        Assert.Equal("4597", Assert.Single(_store.Stripe.Refunds).Value);
        Assert.Contains("$45.97", (await _store.Outbox())[^1].HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Order_stays_active_when_the_refund_fails()
    {
        _store.Stripe.RefundsFail = true;

        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.CancelAsync(1, _store.BuyerId())));

        Assert.Equal((OrderStatus.PaymentReceived, 0m), ((await Order()).Status, (await Order()).RefundedAmount));
        Assert.Equal(8, await _store.Stock(1));
    }

    [Fact]
    public async Task Unpaid_order_can_be_cancelled_unless_the_payment_just_went_through()
    {
        await _store.PutCart(StoreFixture.Item(1, 1));
        await _store.StartCheckout();
        await _store.PlaceOrder();

        _store.Stripe.Status = "succeeded";
        await Assert.ThrowsAsync<BusinessRuleException>(() => Do(x => x.CancelAsync(2, _store.BuyerId())));

        _store.Stripe.Status = "requires_payment_method";
        await Do(x => x.CancelAsync(2, _store.BuyerId()));

        Assert.Equal("canceled", _store.Stripe.Status);
        Assert.Equal(OrderStatus.Cancelled, (await _store.Orders())[1].Status);
        Assert.Empty(_store.Stripe.Refunds);
    }
}
