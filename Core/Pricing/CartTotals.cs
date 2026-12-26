using Core.Entities;

namespace Core.Pricing;

/// <summary>
/// Cart totals in cents. The Stripe charge and the saved order are both built from this,
/// so they can't disagree about rounding.
/// </summary>
public record CartTotals(long Subtotal, long Discount, long Shipping)
{
    public long Total => Subtotal - Discount + Shipping;

    public static CartTotals Calculate(IEnumerable<CartItem> items, AppCoupon? coupon, decimal shippingPrice)
    {
        var subtotal = items.Sum(x => ToCents(x.Price) * x.Quantity);

        return new CartTotals(subtotal, CalculateDiscount(subtotal, coupon), ToCents(shippingPrice));
    }

    public static long ToCents(decimal amount) =>
        (long)Math.Round(amount * 100, MidpointRounding.AwayFromZero);

    public static decimal FromCents(long cents) => cents / 100m;

    private static long CalculateDiscount(long subtotal, AppCoupon? coupon)
    {
        long discount = 0;

        if (coupon?.AmountOff is { } amountOff)
        {
            discount = ToCents(amountOff);
        }
        else if (coupon?.PercentOff is { } percentOff)
        {
            discount = (long)Math.Round(subtotal * percentOff / 100, MidpointRounding.AwayFromZero);
        }

        return Math.Clamp(discount, 0, subtotal);
    }
}
