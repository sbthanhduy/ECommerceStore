using API.DTOs;
using API.Extensions;
using API.RequestHelpers;
using Core.Entities;
using Core.Interfaces;
using Core.Specifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Authorize(Roles = "Admin")]
[Route("api/admin/sales")]
public class SalesController(IUnitOfWork unit) : BaseApiController
{
    /// <summary>All scheduled, running and ended sales, latest first.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SaleDto>>> GetSales()
    {
        var products = await unit.Repository<Product>().ListAsync(new ProductsWithSaleSpecification());
        var now = DateTime.UtcNow;

        return Ok(products.Select(x => x.ToSaleDto(now)).ToList());
    }

    [HttpGet("{productId:int}")]
    public async Task<ActionResult<SaleDto>> GetSale(int productId)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(productId);
        if (product == null) return NotFound();

        return product.ToSaleDto(DateTime.UtcNow);
    }

    [InvalidateCache("api/products")]
    [HttpPut("{productId:int}")]
    public async Task<ActionResult<SaleDto>> SaveSale(int productId, SaveSaleDto dto)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(productId);
        if (product == null) return NotFound();

        var now = DateTime.UtcNow;

        if (dto.EndsAt <= dto.StartsAt) return BadRequest("The sale must end after it starts");
        if (dto.EndsAt <= now) return BadRequest("The end of the sale must be in the future");

        product.RemoveSale();
        product.SaleStartsAt = dto.StartsAt!.Value.UtcDateTime;
        product.SaleEndsAt = dto.EndsAt!.Value.UtcDateTime;
        product.SaleLimit = dto.Limit;

        if (product.Variants.Count == 0)
        {
            product.SalePrice = dto.SalePrice;
        }
        else
        {
            foreach (var price in dto.Variants)
            {
                var variant = product.Variants.Find(x => x.Id == price.Id);
                if (variant == null) return Conflict("The sizes or colours have changed, please reopen the sale");

                variant.SalePrice = price.SalePrice;
            }

            product.UpdateFromVariants();
        }

        if (product.SalePrice == null) return BadRequest("Please enter a sale price");

        if (product.Variants.Select(x => x.SalePrice).Append(product.SalePrice)
            .Any(x => x != null && (x < 0.01m || decimal.Round(x.Value, 2) != x)))
            return BadRequest("Sale prices must be at least $0.01 and have at most two decimals");

        if (product.HasSalePriceAboveRegular)
            return BadRequest("Sale prices must be lower than the regular price");

        await unit.Complete();

        return product.ToSaleDto(now);
    }

    /// <summary>Ends a running sale immediately, or forgets one that hasn't started.</summary>
    [InvalidateCache("api/products")]
    [HttpDelete("{productId:int}")]
    public async Task<ActionResult> RemoveSale(int productId)
    {
        var product = await unit.Repository<Product>().GetByIdAsync(productId);
        if (product == null) return NotFound();

        product.RemoveSale();
        await unit.Complete();

        return NoContent();
    }
}
