using System.Security.Claims;
using API.DTOs;
using API.Extensions;
using Core.Entities;
using Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API.Controllers;

[Authorize]
public class WishlistController(StoreContext context) : BaseApiController
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductViewDto>>> GetWishlist()
    {
        var userId = UserId;

        var products = await context.WishlistItems
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.AddedAt)
            .Select(x => x.Product)
            .ToListAsync();
        var now = DateTime.UtcNow;

        return products.Select(x => x.ToViewDto(now)).ToList();
    }

    [HttpPut("{productId:int}")]
    public async Task<ActionResult> AddProduct(int productId)
    {
        var userId = UserId;

        if (!await context.Products.AnyAsync(x => x.Id == productId)) return NotFound();

        if (!await context.WishlistItems.AnyAsync(x => x.UserId == userId && x.ProductId == productId))
        {
            context.WishlistItems.Add(new WishlistItem { UserId = userId, ProductId = productId });
            await context.SaveChangesAsync();
        }

        return NoContent();
    }

    [HttpDelete("{productId:int}")]
    public async Task<ActionResult> RemoveProduct(int productId)
    {
        var userId = UserId;

        await context.WishlistItems.Where(x => x.UserId == userId && x.ProductId == productId).ExecuteDeleteAsync();

        return NoContent();
    }
}
