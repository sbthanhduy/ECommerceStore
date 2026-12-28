using System.Linq.Expressions;
using Core.Interfaces;

namespace Core.Entities;

public class Product : BaseEntity, IDtoConvertible
{
    public required string Name { get; set; }
    public required string Description { get; set; }

    /// <summary>For a product with variants this is the lowest variant price ("from").</summary>
    public decimal Price { get; set; }

    /// <summary>A small version of the first picture in <see cref="Media"/>, for lists, the cart and orders.</summary>
    public required string PictureUrl { get; set; }
    public required string PicturePublicId  { get; set; }

    /// <summary>Whether <see cref="Media"/> has a video, also for lists.</summary>
    public bool HasVideo { get; set; }

    public required string Type { get; set; }
    public required string Brand { get; set; }

    /// <summary>For a product with variants this is the stock of all variants together.</summary>
    public int QuantityInStock { get; set; }

    public List<ProductVariant> Variants { get; set; } = [];

    /// <summary>Not loaded with the product, see ProductMediaSpecification.</summary>
    public List<ProductMedia> Media { get; set; } = [];

    /// <summary>
    /// Price between SaleStartsAt and SaleEndsAt. For a product with variants this is the lowest price during
    /// the sale, and the variants have their own sale prices. Null means there is no sale.
    /// </summary>
    public decimal? SalePrice { get; set; }
    public DateTime? SaleStartsAt { get; set; }
    public DateTime? SaleEndsAt { get; set; }

    /// <summary>How many one customer can order during the sale, all variants together. Null means no limit.</summary>
    public int? SaleLimit { get; set; }

    public bool IsOnSale(DateTime utcNow) => SalePrice != null && SaleStartsAt <= utcNow && utcNow < SaleEndsAt;

    /// <summary>What a customer pays at this moment.</summary>
    public decimal PriceAt(DateTime utcNow, ProductVariant? variant = null)
    {
        var salePrice = variant == null ? SalePrice : variant.SalePrice;

        return IsOnSale(utcNow) && salePrice != null ? salePrice.Value : variant?.Price ?? Price;
    }

    /// <summary>The same as <see cref="PriceAt"/> for the database, to sort by.</summary>
    public static Expression<Func<Product, object>> PriceForSorting(DateTime utcNow) => x =>
        x.SalePrice != null && x.SaleStartsAt <= utcNow && utcNow < x.SaleEndsAt ? x.SalePrice.Value : x.Price;

    public bool HasSalePriceAboveRegular => Variants.Count == 0
        ? SalePrice >= Price
        : Variants.Exists(x => x.SalePrice >= x.Price);

    public void RemoveSale()
    {
        SalePrice = null;
        SaleStartsAt = SaleEndsAt = null;
        SaleLimit = null;
        Variants.ForEach(x => x.SalePrice = null);
    }

    /// <summary>Call after changing the variants, so lists can sort and filter on the product alone.</summary>
    public void UpdateFromVariants()
    {
        if (Variants.Count == 0) return;

        Price = Variants.Min(x => x.Price);
        QuantityInStock = Variants.Sum(x => x.QuantityInStock);
        SalePrice = Variants.Exists(x => x.SalePrice != null) ? Variants.Min(x => x.SalePrice ?? x.Price) : null;
    }
}
