using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public class ProductDto
{
    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string Description { get; set; } = string.Empty;
    
    [Range(0.01, double.MaxValue, ErrorMessage = "Price must be greater than 0")]
    public decimal Price { get; set; }

    // Required when creating a product, optional when updating one
    public IFormFile? Picture { get; set; }

    [Required, MaxLength(100)]
    public string Type { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string Brand { get; set; } = string.Empty;

    [Range(0, int.MaxValue, ErrorMessage = "Quantity in stock cannot be negative")]
    public int QuantityInStock { get; set; }

    // The stock when the edit form was opened. Items sold since then would otherwise come back.
    public int? OriginalQuantityInStock { get; set; }

    // With variants, the price and stock above are ignored and calculated from these
    public List<ProductVariantDto> Variants { get; set; } = [];
}
