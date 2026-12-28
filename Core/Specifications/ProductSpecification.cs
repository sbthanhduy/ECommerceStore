using Core.Entities;

namespace Core.Specifications;

public class ProductSpecification : BaseSpecification<Product>
{
    public ProductSpecification(ProductSpecParams specParams) : this(specParams, DateTime.UtcNow)
    {
    }

    private ProductSpecification(ProductSpecParams specParams, DateTime utcNow) : base(x =>
        (string.IsNullOrEmpty(specParams.Search) || x.Name.ToLower().Contains(specParams.Search) ||
         x.Brand.ToLower().Contains(specParams.Search) || x.Type.ToLower().Contains(specParams.Search)) &&
        (specParams.Brands.Count == 0 || specParams.Brands.Contains(x.Brand)) &&
        (specParams.Types.Count == 0 || specParams.Types.Contains(x.Type)) &&
        (!specParams.OnSale || (x.SalePrice != null && x.SaleStartsAt <= utcNow && utcNow < x.SaleEndsAt))
    )
    {
        ApplyPaging(specParams.PageSize * (specParams.PageIndex -1), specParams.PageSize);

        switch (specParams.Sort)
        {
            case "priceAsc":
                AddOrderBy(Product.PriceForSorting(utcNow));
                break;
            case "priceDesc":
                AddOrderByDescending(Product.PriceForSorting(utcNow));
                break;
            case "newest":
                AddOrderByDescending(x => x.Id);
                break;
            default:
                AddOrderBy(x => x.Name);
                break;
        }
    }
}
