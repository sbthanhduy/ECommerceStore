using Core.Entities;
using Core.Exceptions;
using Core.Interfaces;
using Core.Pricing;
using Stripe;

namespace Infrastructure.Services;

public class PaymentService(IStripeClient stripeClient, ICartService cartService,
    ICouponService couponService, IUnitOfWork unit) : IPaymentService
{
    public const string CartIdMetadataKey = "cart_id";

    // Stripe rejects smaller card payments in USD
    private const long MinimumChargeInCents = 50;

    public async Task<PricedCart?> CreateOrUpdatePaymentIntent(string cartId)
    {
        var cart = await cartService.GetCartAsync(cartId);

        if (cart == null) return null;

        await ValidateItemsAsync(cart);
        await RefreshCouponAsync(cart);

        var totals = CartTotals.Calculate(cart.Items, cart.Coupon, await GetShippingPriceAsync(cart));

        if (totals.Total < MinimumChargeInCents)
            throw new BusinessRuleException("The order total must be at least $0.50");

        await CreateOrUpdateIntentAsync(cart, totals.Total);

        await cartService.SetCartAsync(cart);

        return new PricedCart(cart, totals);
    }

    public async Task RefundPayment(string paymentIntentId, long? amountInCents, string idempotencyKey)
    {
        var refundOptions = new RefundCreateOptions
        {
            PaymentIntent = paymentIntentId,
            Amount = amountInCents
        };

        try
        {
            var refund = await new RefundService(stripeClient)
                .CreateAsync(refundOptions, new RequestOptions { IdempotencyKey = idempotencyKey });

            if (refund.Status is not ("succeeded" or "pending"))
                throw new BusinessRuleException("The payment provider could not process the refund");
        }
        // For example already refunded in the Stripe dashboard, or not enough balance
        catch (StripeException ex) when (ex.StripeError?.Message != null)
        {
            throw new BusinessRuleException(ex.StripeError.Message);
        }
    }

    public async Task<bool> CancelPayment(string paymentIntentId)
    {
        var service = new PaymentIntentService(stripeClient);
        var intent = await service.GetAsync(paymentIntentId);

        if (intent.Status == "canceled") return true;
        if (intent.Status is "succeeded" or "processing") return false;

        try
        {
            await service.CancelAsync(paymentIntentId);
            return true;
        }
        // The payment went through in between
        catch (StripeException ex) when (ex.StripeError?.Code == "payment_intent_unexpected_state")
        {
            return false;
        }
    }

    private async Task CreateOrUpdateIntentAsync(ShoppingCart cart, long total)
    {
        var service = new PaymentIntentService(stripeClient);

        if (!string.IsNullOrEmpty(cart.PaymentIntentId))
        {
            var existing = await service.GetAsync(cart.PaymentIntentId);

            // A finished intent can't be charged again, so fall through and start a new one
            if (existing.Status is not ("succeeded" or "canceled"))
            {
                if (existing.Amount != total)
                {
                    await service.UpdateAsync(cart.PaymentIntentId, new PaymentIntentUpdateOptions
                    {
                        Amount = total
                    });
                }

                return;
            }
        }

        var intent = await service.CreateAsync(new PaymentIntentCreateOptions
        {
            Amount = total,
            Currency = "usd",
            PaymentMethodTypes = ["card"],
            Metadata = new Dictionary<string, string> { [CartIdMetadataKey] = cart.Id }
        });

        cart.PaymentIntentId = intent.Id;
        cart.ClientSecret = intent.ClientSecret;
    }

    // The cart is written by the browser: take only product ids and quantities from it
    private async Task ValidateItemsAsync(ShoppingCart cart)
    {
        if (cart.Items.Count == 0) throw new BusinessRuleException("Your cart is empty");

        if (cart.Items.Exists(x => x.Quantity < 1))
            throw new BusinessRuleException("Item quantities must be at least 1");

        foreach (var group in cart.Items.GroupBy(x => x.ProductId))
        {
            var product = await unit.Repository<Core.Entities.Product>().GetByIdAsync(group.Key)
                ?? throw new BusinessRuleException(
                    $"{group.First().ProductName} is no longer available, please remove it from your cart");

            if (group.Sum(x => (long)x.Quantity) > product.QuantityInStock)
            {
                throw new BusinessRuleException(product.QuantityInStock > 0
                    ? $"Only {product.QuantityInStock} of {product.Name} left in stock"
                    : $"{product.Name} is out of stock");
            }

            foreach (var item in group)
            {
                item.Price = product.Price;
                item.ProductName = product.Name;
                item.PictureUrl = product.PictureUrl;
            }
        }
    }

    private async Task RefreshCouponAsync(ShoppingCart cart)
    {
        if (cart.Coupon == null) return;

        cart.Coupon = await couponService.GetCouponFromPromoCode(cart.Coupon.PromotionCode)
            ?? throw new BusinessRuleException("Your voucher code is no longer valid, please remove it");
    }

    private async Task<decimal> GetShippingPriceAsync(ShoppingCart cart)
    {
        if (!cart.DeliveryMethodId.HasValue) return 0;

        var deliveryMethod = await unit.Repository<DeliveryMethod>().GetByIdAsync(cart.DeliveryMethodId.Value)
            ?? throw new BusinessRuleException("Please select a delivery method");

        return deliveryMethod.Price;
    }
}
