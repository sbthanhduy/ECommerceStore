namespace Core.Entities.OrderAggregate;

public class ProductItemOrdered
{
    public int ProductId { get; set; }
    public int? VariantId { get; set; }
    public string? VariantName { get; set; }
    public required string ProductName { get; set; }
    public required string PictureUrl { get; set; }
}
