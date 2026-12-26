namespace Core.Entities;

public class WishlistItem : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public required string UserId { get; set; }
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}
