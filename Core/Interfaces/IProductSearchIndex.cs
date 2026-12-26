using Core.Entities;

namespace Core.Interfaces;

/// <summary>Keeps the semantic search index in step with the product catalogue.</summary>
public interface IProductSearchIndex
{
    Task IndexAsync(Product product, CancellationToken token = default);
    Task RemoveAsync(int productId, CancellationToken token = default);
    Task<IReadOnlyList<int>> GetMissingIdsAsync(IReadOnlyList<int> productIds, CancellationToken token = default);
}
