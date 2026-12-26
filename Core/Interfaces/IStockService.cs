using Core.Entities.OrderAggregate;

namespace Core.Interfaces;

/// <summary>
/// Changes stock directly in the database, so any number of customers can buy the same product at the same
/// moment. Always call it inside <see cref="IUnitOfWork.Complete(Func{Task})"/>: stock and order are then
/// saved together or not at all.
/// </summary>
public interface IStockService
{
    /// <summary>Takes items out of stock, or throws a BusinessRuleException if there are not enough left.</summary>
    /// <param name="insteadOf">Items this order had already taken and doesn't need any more.</param>
    Task TakeAsync(IEnumerable<OrderItem> items, IEnumerable<OrderItem>? insteadOf = null);

    /// <summary>For items that are already paid: takes them even if that makes the stock negative.</summary>
    Task TakePaidAsync(IEnumerable<OrderItem> items);

    Task ReturnAsync(IEnumerable<OrderItem> items);
}
