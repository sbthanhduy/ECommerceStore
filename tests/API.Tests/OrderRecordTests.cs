using Core.Entities.OrderAggregate;
using Core.Pricing;
using Core.Specifications;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

/// <summary>An order stays what it was, whatever happens to prices, delivery methods and accounts afterwards.</summary>
public sealed class OrderRecordTests : IDisposable
{
    private readonly StoreFixture _store = new();

    public void Dispose() => _store.Dispose();

    /// <summary>Two pairs of boots for $19.99 and delivery for $5.99.</summary>
    private async Task Order()
    {
        await _store.PutCart(StoreFixture.Item(1, 2));
        await _store.StartCheckout();
        await _store.PlaceOrder();
    }

    private async Task ChangeDeliveryPrice(decimal price)
    {
        await using var db = _store.Db();
        await db.DeliveryMethods.ExecuteUpdateAsync(x => x.SetProperty(d => d.Price, price));
    }

    private async Task ChangeEmail(string from, string to)
    {
        await using var db = _store.Db();
        await db.Users.Where(x => x.Email == from)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.Email, to).SetProperty(u => u.UserName, to));
    }

    private async Task<List<Order>> OrdersOf(string email)
    {
        await using var db = _store.Db();
        return [.. await new UnitOfWork(db).Repository<Order>().ListAsync(new OrderSpecification(_store.BuyerId(email)))];
    }

    [Fact]
    public async Task New_delivery_price_does_not_change_an_old_order()
    {
        await Order();
        await ChangeDeliveryPrice(12m);

        // Paid what was agreed at checkout, although the price went up in between
        await _store.SendWebhook("payment_intent.succeeded");

        var order = Assert.Single(await _store.Orders());
        Assert.Equal((OrderStatus.PaymentReceived, 5.99m, 45.97m, "USD"),
            (order.Status, order.ShippingPrice, order.GetTotal(), order.Currency));
        Assert.Contains("$45.97", (await _store.Outbox())[^1].HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refund_gives_back_the_delivery_price_that_was_paid()
    {
        await Order();
        await _store.SendWebhook("payment_intent.succeeded");
        await ChangeDeliveryPrice(12m);

        await using (var db = _store.Db()) await _store.Fulfilment(db).RefundAsync(1, null, true);

        Assert.Equal("4597", Assert.Single(_store.Stripe.Refunds).Value);
    }

    [Fact]
    public async Task Another_attempt_to_pay_uses_the_new_delivery_price()
    {
        await Order();
        await _store.SendWebhook("payment_intent.payment_failed");
        await ChangeDeliveryPrice(12m);

        await _store.StartCheckout();
        await _store.PlaceOrder();

        var order = Assert.Single(await _store.Orders());
        Assert.Equal((12m, _store.Stripe.Amount), (order.ShippingPrice, CartTotals.ToCents(order.GetTotal())));
    }

    [Fact]
    public async Task Used_delivery_method_cannot_be_deleted()
    {
        await Order();

        await using var db = _store.Db();
        await Assert.ThrowsAnyAsync<Exception>(() => db.DeliveryMethods.ExecuteDeleteAsync());

        Assert.Single(await _store.Orders());
    }

    [Fact]
    public async Task Orders_stay_with_the_account_when_its_email_changes_hands()
    {
        await Order();
        await ChangeEmail(StoreFixture.Email, "new@test.com");

        // Someone else registers the old address
        Assert.Empty(await OrdersOf(StoreFixture.Email));
        await using (var db = _store.Db())
            Assert.Null(await _store.Fulfilment(db).CancelAsync(1, _store.BuyerId(StoreFixture.Email)));

        Assert.Single(await OrdersOf("new@test.com"));
    }

    [Fact]
    public async Task Order_survives_when_the_account_is_deleted()
    {
        await Order();

        await using (var db = _store.Db()) await db.Users.ExecuteDeleteAsync();

        var order = Assert.Single(await _store.Orders());
        Assert.Equal((null, StoreFixture.Email), (order.BuyerId, order.BuyerEmail));
    }
}
