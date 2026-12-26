using API.DTOs;
using API.Extensions;
using API.RequestHelpers;
using CloudinaryDotNet.Actions;
using Core.Entities;
using Core.Interfaces;
using Core.Specifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public class ProductsController(IUnitOfWork unit, IPhotoService photoService,
    IProductSearchIndex searchIndex, ILogger<ProductsController> logger) : BaseApiController
{
    [Cache(30)]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductViewDto>>> GetProducts(
        [FromQuery]ProductSpecParams specParams)
    {
        var spec = new ProductSpecification(specParams);

        var now = DateTime.UtcNow;

        return await CreatePagedResult(unit.Repository<Product>(), spec, specParams.PageIndex, specParams.PageSize,
            x => x.ToViewDto(now));
    }

    [Cache(30)]
    [HttpGet("{id:int}")] // api/products/2
    public async Task<ActionResult<ProductViewDto>> GetProduct(int id)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);

        if (product == null) return NotFound();

        return product.ToViewDto(DateTime.UtcNow);
    }

    [InvalidateCache("api/products")]
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<ProductViewDto>> CreateProduct([FromForm]ProductDto productDto)
    {
        if (FindVariantProblem(productDto) is { } problem) return BadRequest(problem);

        if (productDto.Picture is not { Length: > 0 }) return BadRequest("A product picture is required");

        ImageUploadResult imageUploadResult = await photoService.AddPhotoAsync(productDto.Picture);
        if (imageUploadResult.Error != null) return BadRequest("The picture could not be uploaded");

        var product = productDto.ToEntity(imageUploadResult.SecureUrl.ToString(), imageUploadResult.PublicId);

        unit.Repository<Product>().Add(product);

        if (await unit.Complete())
        {
            await UpdateSearchIndex(() => searchIndex.IndexAsync(product), product.Id);

            return CreatedAtAction("GetProduct", new { id = product.Id }, product.ToViewDto(DateTime.UtcNow));
        }

        return BadRequest("Problem creating product");
    }

    [InvalidateCache("api/products")]
    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult> UpdateProduct(int id, [FromForm]ProductDto productDto)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);
        if (product == null) return NotFound();
        
        if (FindVariantProblem(productDto) is { } problem) return BadRequest(problem);

        if (StockHasChanged(product, productDto))
            return Conflict("Some items were sold in the meantime, please reopen the product");

        var hasSale = product.SaleEndsAt > DateTime.UtcNow;

        // The sale price is stored per variant, or on the product when it has none
        if (product.Variants.Count == 0 != (productDto.Variants.Count == 0))
        {
            if (hasSale) return BadRequest("Please remove the sale of this product before you change its sizes and colours");
            product.RemoveSale();
        }

        product.MapFromDto(productDto);

        if (hasSale && product.HasSalePriceAboveRegular)
            return BadRequest("The price must stay higher than the sale price, please change the sale first");

        string? replacedPictureId = null;

        // Without a new picture the product keeps its current one
        if (productDto.Picture is { Length: > 0 })
        {
            ImageUploadResult imageUploadResult = await photoService.AddPhotoAsync(productDto.Picture);
            if (imageUploadResult.Error != null) return BadRequest("The picture could not be uploaded");

            replacedPictureId = product.PicturePublicId;
            product.PictureUrl = imageUploadResult.SecureUrl.ToString();
            product.PicturePublicId = imageUploadResult.PublicId;
        }
        
        unit.Repository<Product>().Update(product);

        if (await unit.Complete())
        {
            if (!string.IsNullOrEmpty(replacedPictureId)) await photoService.DeletePhotoAsync(replacedPictureId);

            await UpdateSearchIndex(() => searchIndex.IndexAsync(product), product.Id);

            return NoContent();
        }

        return BadRequest("Problem updating the product");
    }

    [InvalidateCache("api/products")]
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<ActionResult> DeleteProduct(int id)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);

        if (product == null) return NotFound();

        unit.Repository<Product>().Remove(product);
        
        if (await unit.Complete())
        {
            if (!string.IsNullOrEmpty(product.PicturePublicId))
            {
                await photoService.DeletePhotoAsync(product.PicturePublicId);
            }

            await UpdateSearchIndex(() => searchIndex.RemoveAsync(id), id);

            return NoContent();
        }

        return BadRequest("Problem deleting the product");
    }

    [Cache(10000)]
    [HttpGet("brands")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetBrands()
    {
        var spec = new BrandListSpecification();

        return Ok(await unit.Repository<Product>().ListAsync(spec));
    }

    [Cache(10000)]
    [HttpGet("types")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetTypes()
    {
        var spec = new TypeListSpecification();

        return Ok(await unit.Repository<Product>().ListAsync(spec));
    }

    private static string? FindVariantProblem(ProductDto productDto)
    {
        var names = productDto.Variants
            .Select(x => $"{x.Size?.Trim()}|{x.Colour?.Trim()}".ToUpperInvariant())
            .ToList();

        if (names.Contains("|")) return "Every variant needs a size or a colour";

        return names.Distinct().Count() < names.Count ? "Every combination of size and colour can only be used once" : null;
    }

    private static bool StockHasChanged(Product product, ProductDto productDto)
    {
        if (productDto.Variants.Count == 0)
        {
            return product.Variants.Count == 0 &&
                IsOutdated(productDto.OriginalQuantityInStock, productDto.QuantityInStock, product.QuantityInStock);
        }

        return product.Variants.Exists(variant => productDto.Variants.Exists(dto => dto.Id == variant.Id &&
            IsOutdated(dto.OriginalQuantityInStock, dto.QuantityInStock, variant.QuantityInStock)));
    }

    private static bool IsOutdated(int? original, int wanted, int current) =>
        original != null && original != current && wanted != original && wanted != current;

    // Semantic search is an extra: an outage of the AI provider must not block catalogue changes
    private async Task UpdateSearchIndex(Func<Task> update, int productId)
    {
        try
        {
            await update();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Search index not updated for product {ProductId}", productId);
        }
    }
}
