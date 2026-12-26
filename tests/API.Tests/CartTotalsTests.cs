using Core.Entities;
using Core.Pricing;
using Xunit;

namespace API.Tests;

public class CartTotalsTests
{
    private static CartItem Item(decimal price, int quantity) => new()
    {
        ProductId = 1, ProductName = "x", PictureUrl = "x", Brand = "x", Type = "x", Price = price, Quantity = quantity
    };

    private static AppCoupon Coupon(decimal? amountOff = null, decimal? percentOff = null) => new()
    {
        Name = "x", CouponId = "x", PromotionCode = "x", AmountOff = amountOff, PercentOff = percentOff
    };

    [Fact]
    public void Shipping_keeps_its_cents()
    {
        Assert.Equal(1000 + 599, CartTotals.Calculate([Item(10m, 1)], null, 5.99m).Total);
    }

    [Fact]
    public void Percentage_discount_is_rounded_to_whole_cents()
    {
        var totals = CartTotals.Calculate([Item(19.99m, 1)], Coupon(percentOff: 10), 0);

        Assert.Equal(200, totals.Discount);
        Assert.Equal(1799, totals.Total);
    }

    [Fact]
    public void Amount_off_is_in_dollars()
    {
        Assert.Equal(1500, CartTotals.Calculate([Item(20m, 1)], Coupon(amountOff: 5), 0).Total);
    }

    [Fact]
    public void Discount_never_exceeds_the_subtotal()
    {
        Assert.Equal(200, CartTotals.Calculate([Item(3m, 1)], Coupon(amountOff: 5), 2m).Total);
    }
}
