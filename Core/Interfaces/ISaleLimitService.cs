using Core.Entities;

namespace Core.Interfaces;

public interface ISaleLimitService
{
    /// <summary>
    /// Throws a BusinessRuleException when the customer would get more of a product than its sale allows,
    /// counting what they ordered earlier in the same sale.
    /// </summary>
    /// <param name="paymentIntentId">An earlier attempt of the same order, which doesn't count.</param>
    Task CheckAsync(string buyerEmail, string? paymentIntentId, IReadOnlyCollection<CartItem> items);
}
