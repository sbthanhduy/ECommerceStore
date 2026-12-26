using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace API.Tests;

/// <summary>Items are reserved when the order is placed, and return when it isn't paid in time.</summary>
public sealed class ReservationTests : IDisposable
{
    private const string Succeeded = "payment_intent.succeeded";
    private const string Failed = "payment_intent.payment_failed";
    private readonly StoreFixture _store = new();

    public void Dispose() => _store.Dispose();

    /// <summary>All 3 watches.</summary>
    private async Task ReserveWatches()
    {
        await _store.PutCart(StoreFixture.Item(2, 3));
        await _store.StartCheckout();
        await _store.PlaceOrder();
    }

    private async Task LetReservationExpire()
    {
        await using (var db = _store.Db())
        {
            (await db.Orders.SingleAsync()).PayBefore = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        await using var services = new ServiceCollection()
            .AddScoped(_ => _store.Db())
            .AddScoped<IOrderFulfilmentService>(x => _store.Fulfilment(x.GetRequiredService<StoreContext>()))
            .BuildServiceProvider();

        await new ExpiredOrdersService(services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ExpiredOrdersService>.Instance).ProcessAsync();
    }

    private async Task<Order> Order() => Assert.Single(await _store.Orders());

    [Fact]
    public async Task Reserved_items_cannot_be_bought_by_someone_else()
    {
        await ReserveWatches();
        Assert.Equal(0, await _store.Stock(2));

        await _store.Carts.DeleteCartAsync(StoreFixture.CartId);
        await _store.PutCart(StoreFixture.Item(2, 1));

        await Assert.ThrowsAsync<BusinessRuleException>(_store.StartCheckout);
    }

    [Fact]
    public async Task Declined_customer_can_try_again_with_the_items_reserved_for_them()
    {
        await ReserveWatches();
        var payBefore = (await Order()).PayBefore;
        await _store.SendWebhook(Failed);
        Assert.Equal(0, await _store.Stock(2));

        await _store.StartCheckout();
        await _store.PlaceOrder();

        Assert.Equal(0, await _store.Stock(2));
        Assert.Equal(payBefore, (await Order()).PayBefore); // trying again doesn't extend it

        await _store.SendWebhook(Succeeded);
        Assert.Equal((OrderStatus.PaymentReceived, null), ((await Order()).Status, (await Order()).PayBefore));
        Assert.Equal(0, await _store.Stock(2));
    }

    [Fact]
    public async Task Unpaid_order_expires_and_its_items_return()
    {
        await ReserveWatches();
        await LetReservationExpire();

        Assert.Equal((OrderStatus.Cancelled, false), ((await Order()).Status, (await Order()).StockReserved));
        Assert.Equal("canceled", _store.Stripe.Status); // so it can't be paid any more
        Assert.Equal(3, await _store.Stock(2));

        // The same cart can check out again
        await _store.StartCheckout();
        Assert.NotNull((await _store.PlaceOrder()).Value);
        Assert.Equal(0, await _store.Stock(2));
    }

    [Fact]
    public async Task Order_paid_at_the_last_moment_is_not_cancelled()
    {
        await ReserveWatches();
        _store.Stripe.Status = "succeeded";
        await LetReservationExpire();

        Assert.Equal(OrderStatus.Pending, (await Order()).Status);
        Assert.Equal(0, await _store.Stock(2));

        await _store.SendWebhook(Succeeded);
        Assert.Equal(OrderStatus.PaymentReceived, (await Order()).Status);
        Assert.Equal(0, await _store.Stock(2));
    }

    [Fact]
    public async Task Cancelling_an_unpaid_order_returns_its_items()
    {
        await ReserveWatches();
        await using var db = _store.Db();
        await _store.Fulfilment(db).CancelAsync(1, StoreFixture.Email);

        Assert.Equal(3, await _store.Stock(2));
    }

    [Fact]
    public async Task Order_from_before_reservations_takes_its_stock_when_paid()
    {
        await ReserveWatches();
        await using (var db = _store.Db())
        {
            var order = await db.Orders.SingleAsync();
            (order.StockReserved, order.PayBefore) = (false, null);
            (await db.Products.SingleAsync(x => x.Id == 2)).QuantityInStock = 1; // sold meanwhile
            await db.SaveChangesAsync();
        }

        await _store.SendWebhook(Succeeded);

        Assert.Equal((OrderStatus.PaymentReceived, true), ((await Order()).Status, (await Order()).StockReserved));
        Assert.Equal(-2, await _store.Stock(2)); // paid orders count, the admin sees it is oversold
    }
}
