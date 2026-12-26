using API.DTOs;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

public sealed class CheckoutTests : IDisposable
{
    private const string Succeeded = "payment_intent.succeeded";
    private const string Failed = "payment_intent.payment_failed";

    private readonly StoreFixture _store = new();

    public void Dispose() => _store.Dispose();

    private async Task<OrderDto> CheckOut(params CartItem[] items)
    {
        await _store.PutCart(items);
        await _store.StartCheckout();
        return (await _store.PlaceOrder()).Value!;
    }

    [Fact]
    public async Task Paid_order_is_marked_paid_and_takes_stock_once()
    {
        var order = await CheckOut(StoreFixture.Item(1, 2));

        Assert.Equal("Pending", order.Status);
        Assert.Equal(8, await _store.Stock(1)); // reserved

        Assert.IsType<OkResult>(await _store.SendWebhook(Succeeded));
        Assert.IsType<OkResult>(await _store.SendWebhook(Succeeded)); // Stripe repeats events

        Assert.Equal(OrderStatus.PaymentReceived, Assert.Single(await _store.Orders()).Status);
        Assert.Equal(8, await _store.Stock(1));
        var email = Assert.Single(await _store.Outbox());
        Assert.Equal(StoreFixture.Email, email.To);
        Assert.Contains("2 x Boots", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("$45.97", email.HtmlBody, StringComparison.Ordinal);
        Assert.Null(await _store.Carts.GetCartAsync(StoreFixture.CartId));
    }

    [Fact]
    public async Task Prices_and_names_come_from_the_database()
    {
        var order = await CheckOut(StoreFixture.Item(1, 2, price: 0.01m));

        Assert.Equal(39.98m, order.Subtotal);
        Assert.Equal("Boots", order.OrderItems[0].ProductName);
        Assert.Equal(3998 + 599, _store.Stripe.Amount);
        Assert.Equal("0042", order.PaymentSummary?.Last4);
    }

    [Theory]
    [InlineData(false, "0007")]
    [InlineData(true, null)]
    public async Task Without_card_details_the_card_is_read_from_stripe(bool stripeFails, string? last4)
    {
        _store.Stripe.ChargesFail = stripeFails;
        await _store.PutCart(StoreFixture.Item(1, 1));
        await _store.StartCheckout();

        Assert.Null((await _store.PlaceOrder(sendCard: false)).Value!.PaymentSummary);

        await _store.SendWebhook(Succeeded);

        var order = Assert.Single(await _store.Orders());
        Assert.Equal(OrderStatus.PaymentReceived, order.Status);
        Assert.Equal(last4, order.PaymentSummary?.Last4);
    }

    [Fact]
    public async Task Percentage_coupon_order_matches_the_payment()
    {
        _store.Stripe.Coupon = new { id = "c", @object = "coupon", name = "10%", percent_off = 10, valid = true };
        await _store.PutCart(StoreFixture.Item(1, 1));
        await AddCoupon();
        await _store.StartCheckout();
        await _store.PlaceOrder();
        await _store.SendWebhook(Succeeded);

        Assert.Equal(1999 - 200 + 599, _store.Stripe.Amount);
        Assert.Equal(OrderStatus.PaymentReceived, Assert.Single(await _store.Orders()).Status);
    }

    [Fact]
    public async Task Amount_off_coupon_uses_stripes_cents()
    {
        _store.Stripe.Coupon = new { id = "c", @object = "coupon", name = "$5", amount_off = 500, valid = true };
        await _store.PutCart(StoreFixture.Item(1, 1));
        await AddCoupon();
        await _store.StartCheckout();

        Assert.Equal(1999 - 500 + 599, _store.Stripe.Amount);
    }

    [Fact]
    public async Task Expired_coupon_is_rejected()
    {
        await _store.PutCart(StoreFixture.Item(1, 1));
        await AddCoupon();

        await Assert.ThrowsAsync<BusinessRuleException>(_store.StartCheckout);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4)] // 3 in stock
    public async Task Impossible_quantities_are_rejected(int quantity)
    {
        await _store.PutCart(StoreFixture.Item(1, 1), StoreFixture.Item(2, quantity));

        await Assert.ThrowsAsync<BusinessRuleException>(_store.StartCheckout);
    }

    [Fact]
    public async Task Paid_cart_cannot_be_swapped_for_expensive_items()
    {
        await CheckOut(StoreFixture.Item(1, 1));
        _store.Stripe.Status = "succeeded";

        await _store.PutCart(StoreFixture.Item(2, 1));
        var beforeWebhook = await _store.PlaceOrder();

        Assert.IsType<BadRequestObjectResult>(beforeWebhook.Result);
        Assert.Equal(19.99m, Assert.Single(await _store.Orders()).Subtotal);
    }

    [Fact]
    public async Task Declined_card_can_be_retried_on_the_same_order()
    {
        await CheckOut(StoreFixture.Item(1, 1));
        await _store.SendWebhook(Failed);
        Assert.Equal(OrderStatus.PaymentFailed, Assert.Single(await _store.Orders()).Status);

        await _store.PutCart(StoreFixture.Item(1, 3));
        await _store.PlaceOrder();
        await _store.SendWebhook(Succeeded);
        await _store.SendWebhook(Failed); // late event

        var order = Assert.Single(await _store.Orders());
        Assert.Equal(OrderStatus.PaymentReceived, order.Status);
        Assert.Equal(3, Assert.Single(order.OrderItems).Quantity);
        Assert.Equal(7, await _store.Stock(1));

        await using var db = _store.Db();
        Assert.Equal(1, await db.OrderItems.CountAsync());
    }

    [Fact]
    public async Task Another_user_cannot_take_over_an_order()
    {
        await CheckOut(StoreFixture.Item(1, 1));

        Assert.IsType<BadRequestObjectResult>((await _store.PlaceOrder("other@test.com")).Result);
    }

    [Fact]
    public async Task Browser_cannot_choose_the_payment_intent()
    {
        await new API.Controllers.CartController(_store.Carts, new Infrastructure.Data.UnitOfWork(_store.Db())).UpdateCart(new ShoppingCart
        {
            Id = StoreFixture.CartId, PaymentIntentId = "pi_stolen", ClientSecret = "stolen"
        });

        Assert.Null((await _store.Carts.GetCartAsync(StoreFixture.CartId))!.PaymentIntentId);
    }

    [Fact]
    public async Task Webhook_rejects_bad_signatures_and_ignores_other_events()
    {
        await CheckOut(StoreFixture.Item(1, 1));

        Assert.IsType<BadRequestObjectResult>(await _store.SendWebhook(Succeeded, signature: "t=1,v1=bad"));
        Assert.IsType<OkResult>(await _store.SendWebhook("payment_intent.created"));
        Assert.Equal(OrderStatus.Pending, Assert.Single(await _store.Orders()).Status);
    }

    [Fact]
    public async Task Simultaneous_stock_changes_do_not_overwrite_each_other()
    {
        await using var first = _store.Db();
        await using var second = _store.Db();
        (await first.Products.SingleAsync(x => x.Id == 1)).QuantityInStock -= 1;
        (await second.Products.SingleAsync(x => x.Id == 1)).QuantityInStock -= 1;

        await first.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    private async Task AddCoupon()
    {
        var cart = (await _store.Carts.GetCartAsync(StoreFixture.CartId))!;
        cart.Coupon = new AppCoupon { Name = "forged", CouponId = "c", PromotionCode = "SAVE", PercentOff = 100 };
        await _store.Carts.SetCartAsync(cart);
    }
}
