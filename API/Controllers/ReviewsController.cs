using System.Security.Claims;
using API.DTOs;
using API.Extensions;
using API.RequestHelpers;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Specifications;
using Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API.Controllers;

[Route("api/products/{productId:int}/reviews")]
public class ReviewsController(StoreContext context) : BaseApiController
{
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [Cache(30, AnonymousOnly = true)]
    [HttpGet]
    public async Task<ActionResult<ProductReviewsDto>> GetReviews(int productId, [FromQuery] PagingParams paging)
    {
        var userId = UserId;
        var reviews = context.Reviews.Where(x => x.ProductId == productId);

        var count = await reviews.CountAsync();
        var average = await reviews.AverageAsync(x => (double?)x.Rating) ?? 0;

        var page = await reviews
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((paging.PageIndex - 1) * paging.PageSize)
            .Take(paging.PageSize)
            .Select(x => new ReviewDto(x.Id, x.AuthorName, x.Rating, x.Comment, x.CreatedAt, x.UserId == userId))
            .ToListAsync();

        return new ProductReviewsDto(Math.Round(average, 1), count, await HasBought(productId), page);
    }

    /// <summary>Adds the customer's review, or replaces the one they wrote earlier.</summary>
    [Authorize]
    [HttpPut]
    public async Task<ActionResult> SaveReview(int productId, SaveReviewDto dto)
    {
        if (!await HasBought(productId)) return BadRequest("Only customers who bought this product can review it");

        var userId = UserId!;
        var user = await context.Users.SingleAsync(x => x.Id == userId);
        var review = await context.Reviews.SingleOrDefaultAsync(x => x.ProductId == productId && x.UserId == userId);

        if (review == null)
        {
            review = new Review { ProductId = productId, UserId = userId, AuthorName = "", Comment = "" };
            context.Reviews.Add(review);
        }

        review.AuthorName = PublicName(user);
        review.Rating = dto.Rating;
        review.Comment = dto.Comment;
        review.CreatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync();
        return NoContent();
    }

    [Authorize]
    [HttpDelete("{id:int}")]
    public async Task<ActionResult> DeleteReview(int productId, int id)
    {
        var review = await context.Reviews.SingleOrDefaultAsync(x => x.Id == id && x.ProductId == productId);

        if (review == null) return NotFound();
        if (review.UserId != UserId && !User.IsInRole("Admin")) return Forbid();

        context.Reviews.Remove(review);
        await context.SaveChangesAsync();
        return NoContent();
    }

    private async Task<bool> HasBought(int productId)
    {
        if (User.Identity?.IsAuthenticated != true) return false;

        var email = User.GetEmail();

        return await context.Orders.AnyAsync(x => x.BuyerEmail == email &&
            (x.Status == OrderStatus.PaymentReceived || x.Status == OrderStatus.Shipped ||
                x.Status == OrderStatus.Delivered) &&
            x.OrderItems.Any(i => i.ItemOrdered.ProductId == productId));
    }

    // Reviews are public: show "Anna B.", never the full name or email address
    private static string PublicName(AppUser user)
    {
        if (string.IsNullOrWhiteSpace(user.FirstName)) return "Customer";

        return string.IsNullOrWhiteSpace(user.LastName) ? user.FirstName : $"{user.FirstName} {user.LastName[0]}.";
    }
}
