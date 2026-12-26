using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public class ProductVariantDto
{
    // Empty for a new variant
    public int? Id { get; set; }

    [StringLength(50)]
    public string? Size { get; set; }

    [StringLength(50)]
    public string? Colour { get; set; }

    [Range(0.01, double.MaxValue, ErrorMessage = "Price must be greater than 0")]
    public decimal Price { get; set; }

    [Range(0, int.MaxValue, ErrorMessage = "Quantity in stock cannot be negative")]
    public int QuantityInStock { get; set; }

    // See ProductDto.OriginalQuantityInStock
    public int? OriginalQuantityInStock { get; set; }
}
