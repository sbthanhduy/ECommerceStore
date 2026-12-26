namespace Core.Entities;

public class Product : BaseEntity
{
    public required string Name { get; set; }
    public required string Description { get; set; }

    /// <summary>For a product with variants this is the lowest variant price ("from").</summary>
    public decimal Price { get; set; }
    public required string PictureUrl { get; set; }
    public required string PicturePublicId  { get; set; }
    public required string Type { get; set; }
    public required string Brand { get; set; }

    /// <summary>For a product with variants this is the stock of all variants together.</summary>
    public int QuantityInStock { get; set; }

    public List<ProductVariant> Variants { get; set; } = [];

    /// <summary>Call after changing the variants, so lists can sort and filter on the product alone.</summary>
    public void UpdateFromVariants()
    {
        if (Variants.Count == 0) return;

        Price = Variants.Min(x => x.Price);
        QuantityInStock = Variants.Sum(x => x.QuantityInStock);
    }

    public void ChangeStock(int? variantId, int change)
    {
        if (Variants.Count == 0 && variantId == null)
        {
            QuantityInStock += change;
            return;
        }

        // The variant (or the product's variants) may have been changed by an admin since the order
        var variant = Variants.Find(x => x.Id == variantId);
        if (variant == null) return;

        variant.QuantityInStock += change;
        UpdateFromVariants();
    }
}
