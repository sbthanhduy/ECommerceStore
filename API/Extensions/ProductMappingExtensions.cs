using API.DTOs;
using Core.Entities;
using Infrastructure.Helpers;

namespace API.Extensions;

public static class ProductMappingExtensions
{
    public static ProductViewDto ToViewDto(this Product product, DateTime utcNow)
    {
        var onSale = product.IsOnSale(utcNow);

        return new ProductViewDto(product.Id, product.Name, product.Description, product.Price,
            onSale ? product.SalePrice : null, onSale ? product.SaleEndsAt : null, onSale ? product.SaleLimit : null,
            product.PictureUrl, product.HasVideo, product.Type, product.Brand, product.QuantityInStock,
            product.Variants.Select(x => new ProductVariantViewDto(x.Id, x.Size, x.Colour, x.Name, x.Price,
                onSale ? x.SalePrice : null, x.QuantityInStock)).ToList());
    }

    public static ProductDetailsDto ToDetailsDto(this Product product, IEnumerable<ProductMedia> media,
        DateTime utcNow)
    {
        var colours = product.Variants.Select(x => x.Colour).ToHashSet();

        // When a colour was removed from the product, its pictures are for all colours
        return new ProductDetailsDto(product.ToViewDto(utcNow), media.Select(x =>
            x.ToViewDto() with { Colour = colours.Contains(x.Colour) ? x.Colour : "" }).ToList());
    }

    public static ProductMediaViewDto ToViewDto(this ProductMedia media)
    {
        var (picture, thumbnail, large) = media.Kind switch
        {
            MediaKind.Picture => (CloudinaryUrls.Picture(media.Url, 1200), CloudinaryUrls.Picture(media.Url, 200),
                CloudinaryUrls.Picture(media.Url, 2000)),
            MediaKind.Video => (CloudinaryUrls.Still(media.Url, 1200), CloudinaryUrls.Still(media.Url, 200),
                CloudinaryUrls.Still(media.Url, 1200)),
            _ => (YouTubeUrl.Still(media.PublicId), YouTubeUrl.Still(media.PublicId), YouTubeUrl.Still(media.PublicId))
        };

        var video = media.Kind switch
        {
            MediaKind.Picture => null,
            MediaKind.Video => CloudinaryUrls.Video(media.Url),
            _ => media.Url
        };

        return new ProductMediaViewDto(media.Id, media.Kind.ToString(), picture, thumbnail, large, video,
            media.Seconds, media.Caption, media.Colour);
    }

    public static SaleDto ToSaleDto(this Product product, DateTime utcNow)
    {
        var status = product.SalePrice == null ? "None"
            : product.IsOnSale(utcNow) ? "Running"
            : product.SaleStartsAt > utcNow ? "Scheduled"
            : "Ended";

        return new SaleDto(product.Id, product.Name, product.PictureUrl, product.Price, product.SalePrice,
            product.SaleStartsAt, product.SaleEndsAt, product.SaleLimit, status,
            product.Variants.Select(x => new SaleVariantDto(x.Id, x.Name, x.Price, x.SalePrice)).ToList());
    }

    public static Product ToEntity(this ProductDto productDto)
    {
        var product = new Product()
        {
            Name = productDto.Name,
            Description = productDto.Description,
            Price = productDto.Price,
            PictureUrl = "", // see MapMedia
            PicturePublicId = "",
            Type = productDto.Type,
            Brand = productDto.Brand,
            QuantityInStock = productDto.QuantityInStock
        };

        product.MapVariants(productDto.Variants);

        return product;
    }

    public static void MapFromDto(this Product product, ProductDto productDto)
    {
        product.Name = productDto.Name;
        product.Description = productDto.Description;
        product.Price = productDto.Price;
        product.Type = productDto.Type;
        product.Brand = productDto.Brand;
        product.QuantityInStock = NewStock(
            productDto.OriginalQuantityInStock, productDto.QuantityInStock, product.QuantityInStock);
        product.MapVariants(productDto.Variants);
    }

    /// <summary>
    /// Gives the product the chosen media in that order, and takes away its others.
    /// </summary>
    /// <param name="media">The current media of the product, and the new ones. Needs one chosen picture.</param>
    public static void MapMedia(this Product product, List<ProductMediaDto> chosen, IReadOnlyList<ProductMedia> media,
        DateTime utcNow)
    {
        foreach (var item in media)
        {
            var position = chosen.FindIndex(x => x.Id == item.Id);

            if (position < 0)
            {
                item.Release(utcNow);
                continue;
            }

            if (item.ProductId == null) product.Media.Add(item);

            item.Position = position;
            item.Caption = chosen[position].Caption?.Trim() ?? "";
            item.Colour = chosen[position].Colour?.Trim() ?? "";
            item.DeleteAfter = null;
        }

        var used = media.Where(x => x.DeleteAfter == null).ToList();
        var main = used.Where(x => x.Kind == MediaKind.Picture).MinBy(x => x.Position)!;
        product.PictureUrl = CloudinaryUrls.Picture(main.Url, 600);
        product.PicturePublicId = main.PublicId;
        product.HasVideo = used.Exists(x => x.Kind != MediaKind.Picture);
    }

    private static void MapVariants(this Product product, List<ProductVariantDto> variantDtos)
    {
        product.Variants.RemoveAll(x => !variantDtos.Exists(dto => dto.Id == x.Id));

        foreach (var dto in variantDtos)
        {
            var variant = dto.Id == null ? null : product.Variants.Find(x => x.Id == dto.Id);

            if (variant == null)
            {
                variant = new ProductVariant();
                product.Variants.Add(variant);
            }

            variant.Size = dto.Size?.Trim() ?? "";
            variant.Colour = dto.Colour?.Trim() ?? "";
            variant.Price = dto.Price;
            variant.QuantityInStock = NewStock(
                dto.OriginalQuantityInStock, dto.QuantityInStock, variant.QuantityInStock);
        }

        product.UpdateFromVariants();
    }

    // When the admin only changed something else, items sold since the form was opened stay sold
    private static int NewStock(int? original, int wanted, int current) => wanted == original ? current : wanted;
}
