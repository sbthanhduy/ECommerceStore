using API.DTOs;
using Core.Entities;

namespace API.Extensions;

public static class ProductMappingExtensions
{
    public static ProductViewDto ToViewDto(this Product product, DateTime utcNow)
    {
        var onSale = product.IsOnSale(utcNow);

        return new ProductViewDto(product.Id, product.Name, product.Description, product.Price,
            onSale ? product.SalePrice : null, onSale ? product.SaleEndsAt : null, onSale ? product.SaleLimit : null,
            product.PictureUrl, product.Type, product.Brand, product.QuantityInStock,
            product.Variants.Select(x => new ProductVariantViewDto(x.Id, x.Size, x.Colour, x.Name, x.Price,
                onSale ? x.SalePrice : null, x.QuantityInStock)).ToList());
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

    public static Product ToEntity(this ProductDto productDto, string pictureUrl ="", string  picturePublicId ="")
    {
        var product = new Product()
        {
            Name = productDto.Name,
            Description = productDto.Description,
            Price = productDto.Price,
            PictureUrl = pictureUrl,
            PicturePublicId = picturePublicId,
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
