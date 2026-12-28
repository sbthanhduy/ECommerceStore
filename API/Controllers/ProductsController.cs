using API.DTOs;
using API.Extensions;
using API.RequestHelpers;
using Core.Entities;
using Core.Interfaces;
using Core.Specifications;
using Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API.Controllers;

public class ProductsController(IUnitOfWork unit, IProductSearchIndex searchIndex,
    ILogger<ProductsController> logger) : BaseApiController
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
    public async Task<ActionResult<ProductDetailsDto>> GetProduct(int id)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);

        if (product == null) return NotFound();

        var media = await unit.Repository<ProductMedia>().ListAsync(new ProductMediaSpecification(id));

        return product.ToDetailsDto(media, DateTime.UtcNow);
    }

    [Cache(30)]
    [HttpGet("{id:int}/similar")]
    public async Task<ActionResult<IReadOnlyList<ProductViewDto>>> GetSimilarProducts(int id)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);

        if (product == null) return NotFound();

        var similar = await unit.Repository<Product>().ListAsync(new SimilarProductsSpecification(product, 4));
        var now = DateTime.UtcNow;

        return Ok(similar.Select(x => x.ToViewDto(now)).ToList());
    }

    [InvalidateCache("api/products")]
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<ProductViewDto>> CreateProduct([FromForm]ProductDto productDto)
    {
        if (FindVariantProblem(productDto) is { } problem) return BadRequest(problem);

        var product = productDto.ToEntity();

        if (await SetMedia(product, productDto.Media ?? []) is { } mediaProblem) return BadRequest(mediaProblem);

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

        if (productDto.Media != null && await SetMedia(product, productDto.Media) is { } mediaProblem)
            return BadRequest(mediaProblem);

        unit.Repository<Product>().Update(product);

        if (await unit.Complete())
        {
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

        foreach (var media in await unit.Repository<ProductMedia>().ListAsync(new ProductMediaSpecification(id)))
            media.Release(DateTime.UtcNow);

        unit.Repository<Product>().Remove(product);
        
        if (await unit.Complete())
        {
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

    /// <summary>The types with a picture for the home page, those with the most products first.</summary>
    [Cache(10000)]
    [HttpGet("categories")]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetCategories([FromServices] StoreContext context)
    {
        return await context.Products
            .GroupBy(x => x.Type)
            .OrderByDescending(x => x.Count()).ThenBy(x => x.Key)
            .Select(x => new CategoryDto(x.Key, x.Count(), x
                .OrderByDescending(p => p.QuantityInStock > 0).ThenByDescending(p => p.Id)
                .Select(p => p.PictureUrl).First()))
            .ToListAsync();
    }

    // Returns what is wrong with the chosen media, or null when the product has them now
    private async Task<string?> SetMedia(Product product, List<ProductMediaDto> chosen)
    {
        var now = DateTime.UtcNow;
        var media = await unit.Repository<ProductMedia>()
            .ListAsync(new ProductMediaSpecification(product.Id, chosen.ConvertAll(x => x.Id), now));

        if (chosen.Exists(x => media.All(m => m.Id != x.Id)))
            return "A picture or video was removed in the meantime. Please delete it here and add it again";

        if (!media.Any(m => m.Kind == MediaKind.Picture && chosen.Exists(x => x.Id == m.Id)))
            return "A product needs at least one picture";

        product.MapMedia(chosen, media, now);

        return null;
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
