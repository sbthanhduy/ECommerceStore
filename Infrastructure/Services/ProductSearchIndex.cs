using System.Globalization;
using Core.Entities;
using Core.Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;

namespace Infrastructure.Services;

public class ProductSearchIndex(IEmbeddingGenerator<string, Embedding<float>> embeddings,
    VectorStoreCollection<string, ProductVector> collection) : IProductSearchIndex
{
    private const int MaxResults = 5;

    public async Task IndexAsync(Product product, CancellationToken token = default)
    {
        await collection.EnsureCollectionExistsAsync(token);

        var embedding = await embeddings.GenerateVectorAsync(product.Description, cancellationToken: token);

        await collection.UpsertAsync(new ProductVector
        {
            Id = ToKey(product.Id),
            ProductId = product.Id,
            Name = product.Name,
            Price = product.Price,
            Description = product.Description,
            Type = product.Type,
            Brand = product.Brand,
            DescriptionEmbedding = embedding
        }, token);
    }

    public Task RemoveAsync(int productId, CancellationToken token = default)
    {
        return collection.DeleteAsync(ToKey(productId), token);
    }

    public async Task<IReadOnlyList<int>> SearchAsync(string text, CancellationToken token = default)
    {
        var embedding = await embeddings.GenerateVectorAsync(text, cancellationToken: token);

        return await collection.SearchAsync(embedding, MaxResults, cancellationToken: token)
            .Select(x => x.Record.ProductId)
            .ToListAsync(token);
    }

    public async Task<IReadOnlyList<int>> GetMissingIdsAsync(IReadOnlyList<int> productIds,
        CancellationToken token = default)
    {
        await collection.EnsureCollectionExistsAsync(token);

        var missing = new List<int>();

        foreach (var id in productIds)
        {
            if (await collection.GetAsync(ToKey(id), cancellationToken: token) == null) missing.Add(id);
        }

        return missing;
    }

    private static string ToKey(int productId) => productId.ToString(CultureInfo.InvariantCulture);
}
