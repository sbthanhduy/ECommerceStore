using Core.Entities;
using Core.Interfaces;
using Stripe;

namespace Infrastructure.Services;

public class CouponService(IStripeClient stripeClient) : ICouponService
{
    public async Task<AppCoupon?> GetCouponFromPromoCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        var promotionService = new PromotionCodeService(stripeClient);

        var options = new PromotionCodeListOptions
        {
            Code = code,
            Active = true
        };

        var promotionCodes = await promotionService.ListAsync(options);

        var promotionCode = promotionCodes.FirstOrDefault();

        if (promotionCode?.Coupon is not { Valid: true } coupon) return null;

        return new AppCoupon
        {
            Name = coupon.Name ?? promotionCode.Code,
            // Stripe amounts are in cents, the rest of the app works in dollars
            AmountOff = coupon.AmountOff / 100m,
            PercentOff = coupon.PercentOff,
            CouponId = coupon.Id,
            PromotionCode = promotionCode.Code
        };
    }
}
