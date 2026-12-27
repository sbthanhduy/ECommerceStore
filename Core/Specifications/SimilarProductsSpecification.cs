using Core.Entities;

namespace Core.Specifications;

/// <summary>Other products a customer can buy now: first of the same type and brand, then type, then brand.</summary>
public class SimilarProductsSpecification : BaseSpecification<Product>
{
    public SimilarProductsSpecification(Product product, int count) : base(x =>
        x.Id != product.Id && x.QuantityInStock > 0 && (x.Type == product.Type || x.Brand == product.Brand))
    {
        AddOrderByDescending(x => (x.Type == product.Type ? 2 : 0) + (x.Brand == product.Brand ? 1 : 0));
        ApplyPaging(0, count);
    }
}
