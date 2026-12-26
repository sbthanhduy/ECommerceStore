namespace API.DTOs;

public class OrderItemDto
{
    public int ProductId { get; set; }
    public int? VariantId { get; set; }
    public string? VariantName { get; set; }
    public required string ProductName { get; set; }
    public required string PictureUrl { get; set; }
    public decimal Price { get; set; }
    public int Quantity { get; set; }
}