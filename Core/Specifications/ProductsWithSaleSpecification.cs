using Core.Entities;

namespace Core.Specifications;

public class ProductsWithSaleSpecification : BaseSpecification<Product>
{
    public ProductsWithSaleSpecification() : base(x => x.SalePrice != null)
    {
        AddOrderByDescending(x => x.SaleStartsAt!);
    }
}
