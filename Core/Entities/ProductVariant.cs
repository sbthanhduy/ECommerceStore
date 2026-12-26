namespace Core.Entities;

/// <summary>A size and/or colour of a product, with its own price and stock.</summary>
public class ProductVariant : BaseEntity
{
    public int ProductId { get; set; }
    public string Size { get; set; } = "";
    public string Colour { get; set; } = "";
    public decimal Price { get; set; }
    public int QuantityInStock { get; set; }

    public string Name => string.Join(" / ", new[] { Size, Colour }.Where(x => x.Length > 0));
}
