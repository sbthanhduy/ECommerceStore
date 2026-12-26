namespace API.DTOs;

/// <summary>
/// What customers see of a product. The sale is only filled in while it is running, so scheduled sales stay secret.
/// </summary>
public record ProductViewDto(int Id, string Name, string Description, decimal Price, decimal? SalePrice,
    DateTime? SaleEndsAt, int? SaleLimit, string PictureUrl, string Type, string Brand, int QuantityInStock,
    IReadOnlyList<ProductVariantViewDto> Variants);

public record ProductVariantViewDto(int Id, string Size, string Colour, string Name, decimal Price,
    decimal? SalePrice, int QuantityInStock);
