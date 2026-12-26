using System.Globalization;
using Core.Entities;
using Core.Interfaces;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel.Embeddings;

#pragma warning disable SKEXP0001

namespace Infrastructure.Services;

public class ProductSearchIndex(ITextEmbeddingGenerationService embeddings,
    IVectorStoreRecordCollection<string, ProductVector> collection) : IProductSearchIndex
{
    public async Task IndexAsync(Product product, CancellationToken token = default)
    {
        await collection.CreateCollectionIfNotExistsAsync(token);

        var embedding = await embeddings.GenerateEmbeddingAsync(product.Description, cancellationToken: token);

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

    public async Task<IReadOnlyList<int>> GetMissingIdsAsync(IReadOnlyList<int> productIds,
        CancellationToken token = default)
    {
        await collection.CreateCollectionIfNotExistsAsync(token);

        var missing = new List<int>();

        foreach (var id in productIds)
        {
            if (await collection.GetAsync(ToKey(id), cancellationToken: token) == null) missing.Add(id);
        }

        return missing;
    }

    private static string ToKey(int productId) => productId.ToString(CultureInfo.InvariantCulture);
}
