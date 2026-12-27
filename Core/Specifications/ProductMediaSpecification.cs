using Core.Entities;

namespace Core.Specifications;

public class ProductMediaSpecification : BaseSpecification<ProductMedia>
{
    public ProductMediaSpecification(int productId) : base(x => x.ProductId == productId)
    {
        AddOrderBy(x => x.Position);
    }

    /// <summary>The media of a product, and of the given ones those that were uploaded for it but not saved yet.</summary>
    public ProductMediaSpecification(int productId, List<int> uploadedIds, DateTime utcNow) : base(x =>
        x.ProductId == productId ||
        (x.ProductId == null && x.DeleteAfter > utcNow && uploadedIds.Contains(x.Id)))
    {
    }
}
