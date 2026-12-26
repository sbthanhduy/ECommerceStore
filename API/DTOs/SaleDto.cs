using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

/// <summary>The sale of a product for admins, also when it hasn't started yet.</summary>
public record SaleDto(int ProductId, string ProductName, string PictureUrl, decimal Price, decimal? SalePrice,
    DateTime? StartsAt, DateTime? EndsAt, int? Limit, string Status, IReadOnlyList<SaleVariantDto> Variants);

public record SaleVariantDto(int Id, string Name, decimal Price, decimal? SalePrice);

public class SaveSaleDto
{
    /// <summary>Only for products without variants.</summary>
    public decimal? SalePrice { get; set; }

    /// <summary>Variants without a price are not part of the sale.</summary>
    public List<SaveSaleVariantDto> Variants { get; set; } = [];

    [Required]
    public DateTimeOffset? StartsAt { get; set; }

    [Required]
    public DateTimeOffset? EndsAt { get; set; }

    [Range(1, 1000, ErrorMessage = "The limit per customer must be between 1 and 1000")]
    public int? Limit { get; set; }
}

public class SaveSaleVariantDto
{
    public int Id { get; set; }
    public decimal? SalePrice { get; set; }
}
