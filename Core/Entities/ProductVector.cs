using Microsoft.Extensions.VectorData;

namespace Core.Entities;

public class ProductVector 
{
    [VectorStoreKey]
    public string Id { get; set; }
    
    [VectorStoreData(IsIndexed = true)]
    public required int ProductId { get; set; }
    
    [VectorStoreData(IsIndexed = true)]
    public required string Name { get; set; }
    
    [VectorStoreData(IsFullTextIndexed = true)]
    public required string Description { get; set; }
    
    [VectorStoreData(IsIndexed = true)]
    public decimal Price { get; set; }
    
    [VectorStoreData(IsIndexed = true)]
    public required string Type { get; set; }
    
    [VectorStoreData(IsIndexed = true)]
    public required string Brand { get; set; }
    
    [VectorStoreVector(1536, DistanceFunction = DistanceFunction.CosineSimilarity, IndexKind = IndexKind.Hnsw)]
    public ReadOnlyMemory<float>? DescriptionEmbedding { get; set; }

}
