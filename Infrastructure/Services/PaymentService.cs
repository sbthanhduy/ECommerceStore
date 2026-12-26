using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Core.Pricing;
using Core.Specifications;
using Stripe;

namespace Infrastructure.Services;

public class PaymentService(IStripeClient stripeClient, ICartService cartService,
    ICouponService couponService, ITaxService taxService, ISaleLimitService saleLimits, IUnitOfWork unit)
    : IPaymentService
{
    public const string CartIdMetadataKey = "cart_id";

    // Stripe rejects smaller card payments in USD
    private const long MinimumChargeInCents = 50;

    public async Task<PricedCart?> CreateOrUpdatePaymentIntent(string cartId, string buyerId)
    {
        var cart = await cartService.GetCartAsync(cartId);

        if (cart == null) return null;

        await ValidateItemsAsync(cart);
        await saleLimits.CheckAsync(buyerId, cart.PaymentIntentId, cart.Items);
        await RefreshCouponAsync(cart);

        var tax = taxService.GetTax(cart.Country)
            ?? throw new BusinessRuleException("Sorry, we don't deliver to this country yet");

        var totals = CartTotals.Calculate(cart.Items, cart.Coupon, await GetShippingPriceAsync(cart), tax);

        if (totals.Total < MinimumChargeInCents)
            throw new BusinessRuleException("The order total must be at least $0.50");

        await CreateOrUpdateIntentAsync(cart, totals.Total);

        await cartService.SetCartAsync(cart);

        return new PricedCart(cart, totals, tax);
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

    public async Task<PaymentSummary?> GetCard(string chargeId)
    {
        var charge = await new ChargeService(stripeClient).GetAsync(chargeId);
        var card = charge.PaymentMethodDetails?.Card;

        return card == null ? null : new PaymentSummary
        {
            Last4 = card.Last4, Brand = card.Brand, ExpMonth = (int)card.ExpMonth, ExpYear = (int)card.ExpYear
        };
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
            Currency = StoreCurrency.Code.ToLowerInvariant(),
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

        var reserved = await GetReservedItemsAsync(cart);
        var now = DateTime.UtcNow;

        foreach (var group in cart.Items.GroupBy(x => (x.ProductId, x.VariantId)))
        {
            var product = await unit.Repository<Core.Entities.Product>().GetByIdAsync(group.Key.ProductId)
                ?? throw new BusinessRuleException(
                    $"{group.First().ProductName} is no longer available, please remove it from your cart");

            var variant = FindVariant(product, group.Key.VariantId);
            var name = variant == null ? product.Name : $"{product.Name} ({variant.Name})";
            var reservedItems = reserved
                .Where(x => (x.ItemOrdered.ProductId, x.ItemOrdered.VariantId) == group.Key).ToList();
            var reservedQuantity = reservedItems.Sum(x => x.Quantity);
            var stock = (variant?.QuantityInStock ?? product.QuantityInStock) + reservedQuantity;
            var quantity = group.Sum(x => (long)x.Quantity);

            if (quantity > stock)
            {
                throw new BusinessRuleException(stock > 0
                    ? $"Only {stock} of {name} left in stock"
                    : $"{name} is out of stock");
            }

            var price = product.PriceAt(now, variant);

            // Ordered during the sale, and trying another card after it ended
            if (reservedQuantity >= quantity) price = Math.Min(price, reservedItems.Max(x => x.Price));

            foreach (var item in group)
            {
                item.Price = price;
                item.VariantName = variant?.Name;
                item.ProductName = product.Name;
                item.PictureUrl = product.PictureUrl;
            }
        }
    }

    // After a declined card the items are still reserved for this customer, so they can try again
    private async Task<List<OrderItem>> GetReservedItemsAsync(ShoppingCart cart)
    {
        if (string.IsNullOrEmpty(cart.PaymentIntentId)) return [];

        var order = await unit.Repository<Order>()
            .GetEntityWithSpec(new OrderSpecification(cart.PaymentIntentId, true));

        return order is { StockReserved: true, Status: OrderStatus.Pending or OrderStatus.PaymentFailed }
            ? order.OrderItems
            : [];
    }

    private static ProductVariant? FindVariant(Core.Entities.Product product, int? variantId)
    {
        if (product.Variants.Count == 0 && variantId == null) return null;

        return product.Variants.Find(x => x.Id == variantId) ?? throw new BusinessRuleException(
            $"Please remove {product.Name} from your cart and choose an available size or colour");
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
