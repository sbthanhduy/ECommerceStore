using API.DTOs;
using Core.Entities;

namespace API.Extensions;

public static class ProductMappingExtensions
{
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
