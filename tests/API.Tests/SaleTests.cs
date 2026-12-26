using API.Controllers;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Core.Specifications;
using Infrastructure;
using Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

/// <summary>What customers pay, and how many they can buy, while a product is on sale.</summary>
public sealed class SaleTests : IDisposable
{
    private readonly StoreFixture _store = new();

    public void Dispose() => _store.Dispose();

    /// <summary>The boots cost 19.99, and 12.50 in this sale.</summary>
    private async Task PutBootsOnSale(int? limit = null, int startsIn = -60, int endsIn = 60)
    {
        await using var db = _store.Db();
        var boots = await db.Products.SingleAsync(x => x.Id == 1);
        (boots.SalePrice, boots.SaleLimit) = (12.5m, limit);
        (boots.SaleStartsAt, boots.SaleEndsAt) =
            (DateTime.UtcNow.AddMinutes(startsIn), DateTime.UtcNow.AddMinutes(endsIn));
        await db.SaveChangesAsync();
    }

    private async Task Order(int quantity, string email = StoreFixture.Email)
    {
        await _store.Carts.DeleteCartAsync(StoreFixture.CartId);
        await _store.PutCart(StoreFixture.Item(1, quantity));
        await _store.StartCheckout();
        await _store.PlaceOrder(email);
    }

    private async Task<Order> LastOrder() => (await _store.Orders())[^1];

    [Theory]
    [InlineData(-60, 60, 12.5)]
    [InlineData(10, 60, 19.99)]
    [InlineData(-60, -1, 19.99)]
    public async Task Sale_price_is_charged_only_during_the_sale(int startsIn, int endsIn, decimal expected)
    {
        await PutBootsOnSale(null, startsIn, endsIn);
        await Order(2);

        Assert.Equal(expected * 2, (await LastOrder()).Subtotal);
        Assert.Equal((long)((expected * 2 + 5.99m) * 100), _store.Stripe.Amount);
    }

    [Fact]
    public async Task Only_variants_with_a_sale_price_are_cheaper()
    {
        int medium, large;
        await using (var db = _store.Db())
        {
            var boots = await db.Products.SingleAsync(x => x.Id == 1);
            boots.Variants.Add(new ProductVariant { Size = "M", Price = 20m, QuantityInStock = 5 });
            boots.Variants.Add(new ProductVariant { Size = "L", Price = 30m, SalePrice = 15m, QuantityInStock = 5 });
            boots.UpdateFromVariants();
            (boots.SaleStartsAt, boots.SaleEndsAt) = (DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(1));
            await db.SaveChangesAsync();
            (medium, large) = (boots.Variants[0].Id, boots.Variants[1].Id);
            Assert.Equal((20m, 15m), (boots.Price, boots.SalePrice));
        }

        var items = new[] { StoreFixture.Item(1, 1), StoreFixture.Item(1, 1) };
        (items[0].VariantId, items[1].VariantId) = (medium, large);
        await _store.PutCart(items);
        await _store.StartCheckout();
        await _store.PlaceOrder();

        Assert.Equal(35m, (await LastOrder()).Subtotal);
    }

    [Fact]
    public async Task Limit_counts_earlier_orders_of_the_same_customer()
    {
        await PutBootsOnSale(limit: 3);

        Assert.Equal("You can buy at most 3 of Boots during the sale",
            (await Assert.ThrowsAsync<BusinessRuleException>(() => Order(4))).Message);

        await Order(2);
        await _store.SendWebhook("payment_intent.succeeded");

        Assert.Equal("You can buy at most 3 of Boots during the sale, and you already ordered 2",
            (await Assert.ThrowsAsync<BusinessRuleException>(() => Order(2))).Message);
        await Order(1);
    }

    [Fact]
    public async Task Cancelled_orders_and_orders_before_the_sale_do_not_count()
    {
        await Order(3);
        await using (var db = _store.Db())
        {
            (await db.Orders.SingleAsync()).OrderDate = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }
        await PutBootsOnSale(limit: 2);
        await Order(2);

        await using (var db = _store.Db())
            await _store.Fulfilment(db).CancelAsync((await LastOrder()).Id, StoreFixture.Email);

        await Order(2);
    }

    [Fact]
    public async Task Declined_customer_keeps_the_sale_price_and_is_not_counted_twice()
    {
        await PutBootsOnSale(limit: 2);
        await Order(2);
        await _store.SendWebhook("payment_intent.payment_failed");

        await _store.StartCheckout();
        await _store.PlaceOrder();

        await PutBootsOnSale(limit: 2, endsIn: -1);
        await _store.StartCheckout();
        await _store.PlaceOrder();

        Assert.Equal(25m, Assert.Single(await _store.Orders()).Subtotal);
    }

    [Fact]
    public async Task Cart_shows_the_price_of_this_moment()
    {
        await _store.PutCart(StoreFixture.Item(1, 1, 19.99m));
        await PutBootsOnSale();

        await using var db = _store.Db();
        var result = await new CartController(_store.Carts, new UnitOfWork(db)).GetCartById(StoreFixture.CartId);

        var cart = Assert.IsType<ShoppingCart>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(12.5m, Assert.Single(cart.Items).Price);
    }

    [Fact]
    public void Sorting_by_price_uses_the_sale_price()
    {
        var now = DateTime.UtcNow;
        var price = Product.PriceForSorting(now).Compile();
        var boots = new Product
        {
            Name = "Boots", Description = "", PictureUrl = "", PicturePublicId = "", Type = "", Brand = "",
            Price = 20m, SalePrice = 10m, SaleStartsAt = now.AddHours(-1), SaleEndsAt = now.AddHours(1)
        };

        Assert.Equal(10m, price(boots));
        boots.SaleEndsAt = now;
        Assert.Equal(20m, price(boots));
    }
}
