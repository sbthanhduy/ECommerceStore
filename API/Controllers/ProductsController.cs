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
    [Cache(600)]
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<Product>>> GetProducts(
        [FromQuery]ProductSpecParams specParams)
    {
        var spec = new ProductSpecification(specParams);

        return await CreatePagedResult(unit.Repository<Product>(), spec, specParams.PageIndex, specParams.PageSize);
    }

    [Cache(600)]
    [HttpGet("{id:int}")] // api/products/2
    public async Task<ActionResult<Product>> GetProduct(int id)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(id);

        if (product == null) return NotFound();

        return product;
    }

    [InvalidateCache("api/products")]
    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<Product>> CreateProduct([FromForm]ProductDto productDto)
    {
        if (productDto.Picture is not { Length: > 0 }) return BadRequest("A product picture is required");

        ImageUploadResult imageUploadResult = await photoService.AddPhotoAsync(productDto.Picture);
        if (imageUploadResult.Error != null) return BadRequest("The picture could not be uploaded");

        var product = productDto.ToEntity(imageUploadResult.SecureUrl.ToString(), imageUploadResult.PublicId);

        unit.Repository<Product>().Add(product);

        if (await unit.Complete())
        {
            await UpdateSearchIndex(() => searchIndex.IndexAsync(product), product.Id);

            return CreatedAtAction("GetProduct", new { id = product.Id }, product);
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
        
        if (productDto.OriginalQuantityInStock is { } original && original != product.QuantityInStock &&
            productDto.QuantityInStock != product.QuantityInStock)
        {
            return Conflict($"The stock has changed to {product.QuantityInStock} in the meantime, please reopen the product");
        }

        product.MapFromDto(productDto);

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
