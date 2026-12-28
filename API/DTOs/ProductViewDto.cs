namespace API.DTOs;

/// <summary>
/// What customers see of a product. The sale is only filled in while it is running, so scheduled sales stay secret.
/// </summary>
public record ProductViewDto(int Id, string Name, string Description, decimal Price, decimal? SalePrice,
    DateTime? SaleEndsAt, int? SaleLimit, string PictureUrl, bool HasVideo, string Type, string Brand,
    int QuantityInStock, IReadOnlyList<ProductVariantViewDto> Variants);

public record ProductVariantViewDto(int Id, string Size, string Colour, string Name, decimal Price,
    decimal? SalePrice, int QuantityInStock);

/// <summary>All products of one type, with a picture of one of them.</summary>
public record CategoryDto(string Name, int Count, string PictureUrl);

/// <summary>For the page of the product. Lists don't need all pictures.</summary>
public record ProductDetailsDto : ProductViewDto
{
    public ProductDetailsDto(ProductViewDto product, IReadOnlyList<ProductMediaViewDto> media) : base(product)
    {
        Media = media;
    }

    public IReadOnlyList<ProductMediaViewDto> Media { get; }
}
