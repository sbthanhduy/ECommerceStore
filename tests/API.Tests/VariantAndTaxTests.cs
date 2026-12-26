using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

public sealed class VariantAndTaxTests : IAsyncLifetime
{
    private readonly StoreFixture _store = new();
    private int _medium;
    private int _large;

    public async Task InitializeAsync()
    {
        await using var db = _store.Db();
        var boots = await db.Products.SingleAsync(x => x.Id == 1);
        boots.Variants.Add(new ProductVariant { Size = "M", Price = 20m, QuantityInStock = 5 });
        boots.Variants.Add(new ProductVariant { Size = "L", Price = 30m, QuantityInStock = 1 });
        boots.UpdateFromVariants();
        await db.SaveChangesAsync();
        _medium = boots.Variants[0].Id;
        _large = boots.Variants[1].Id;
    }

    public Task DisposeAsync()
    {
        _store.Dispose();
        return Task.CompletedTask;
    }

    private static CartItem Boots(int? variantId, int quantity)
    {
        var item = StoreFixture.Item(1, quantity);
        item.VariantId = variantId;
        return item;
    }

    [Fact]
    public async Task Each_variant_has_its_own_price_and_stock()
    {
        await _store.PutCart(Boots(_medium, 2), Boots(_large, 1));
        await _store.StartCheckout();
        var order = (await _store.PlaceOrder()).Value!;
        await _store.SendWebhook("payment_intent.succeeded");

        Assert.Equal(70m, order.Subtotal);
        Assert.Equal(["M", "L"], order.OrderItems.Select(x => x.VariantName));
        Assert.Contains("2 x Boots (M)", (await _store.Outbox())[0].HtmlBody, StringComparison.Ordinal);

        await using (var db = _store.Db())
        {
            var boots = await db.Products.SingleAsync(x => x.Id == 1);
            Assert.Equal([3, 0], boots.Variants.OrderBy(x => x.Id).Select(x => x.QuantityInStock));
            Assert.Equal(3, boots.QuantityInStock);

            await _store.Fulfilment(db).CancelAsync(1, StoreFixture.Email);
        }

        Assert.Equal(6, await _store.Stock(1));
    }

    [Fact]
    public async Task Sold_out_unknown_or_missing_variant_is_rejected()
    {
        foreach (var item in new[] { Boots(_large, 2), Boots(999, 1), Boots(null, 1) })
        {
            await _store.PutCart(item);
            await Assert.ThrowsAsync<BusinessRuleException>(_store.StartCheckout);
        }
    }

    [Fact]
    public async Task Order_records_the_tax_that_is_part_of_the_price()
    {
        await _store.PutCart(StoreFixture.Item(2, 1));
        await _store.StartCheckout();
        var order = (await _store.PlaceOrder()).Value!;
        await _store.SendWebhook("payment_intent.succeeded");

        // 1005.99 * 8 / 108
        Assert.Equal((1005.99m, 74.52m, 8m, true), (order.Total, order.TaxAmount, order.TaxPercent, order.TaxIncluded));
        Assert.Equal(100599, _store.Stripe.Amount);
        Assert.Contains("Includes VAT 8%", (await _store.Outbox())[0].HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tax_on_top_is_charged_and_matches_the_payment()
    {
        await _store.PutCart(StoreFixture.Item(2, 1));
        await _store.StartCheckout();
        var order = (await _store.PlaceOrder(country: "sg")).Value!;
        await _store.SendWebhook("payment_intent.succeeded");

        // 1005.99 + 9%
        Assert.Equal((1096.53m, 90.54m, "GST"), (order.Total, order.TaxAmount, order.TaxName));
        Assert.Equal(109653, _store.Stripe.Amount);
        Assert.Equal(OrderStatus.PaymentReceived, Assert.Single(await _store.Orders()).Status);
    }

    [Fact]
    public async Task Countries_we_do_not_sell_to_are_rejected()
    {
        await _store.PutCart(StoreFixture.Item(2, 1));
        await _store.StartCheckout();

        await Assert.ThrowsAsync<BusinessRuleException>(() => _store.PlaceOrder(country: "US"));
        Assert.Empty(await _store.Orders());
    }

    [Theory]
    [InlineData("2026-12-31T16:59:59Z", 8)]
    [InlineData("2026-12-31T17:00:00Z", 10)] // midnight in Vietnam
    public void New_rate_starts_at_local_midnight(string utcNow, int expected)
    {
        Assert.Equal(expected, StoreFixture.Taxes(new FixedClock(utcNow)).GetTax(null)!.RatePercent);
    }
}
