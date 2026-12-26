using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

public record SaveReviewDto([Range(1, 5)] int Rating, [Required, StringLength(2000)] string Comment);

public record ReviewDto(int Id, string AuthorName, int Rating, string Comment, DateTime CreatedAt, bool IsMine);

public record ProductReviewsDto(double AverageRating, int Count, bool CanReview, IReadOnlyList<ReviewDto> Reviews);
