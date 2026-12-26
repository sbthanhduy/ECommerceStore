namespace Core.Entities;

public class Review : BaseEntity
{
    public int ProductId { get; set; }
    public required string UserId { get; set; }
    public required string AuthorName { get; set; }
    public int Rating { get; set; }
    public required string Comment { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
