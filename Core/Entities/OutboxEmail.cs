namespace Core.Entities;

/// <summary>
/// An email waiting to be sent. Saved in the same transaction as the change it is about,
/// so a mail server outage never loses an email or blocks an order.
/// </summary>
public class OutboxEmail : BaseEntity
{
    public required string To { get; set; }
    public required string Subject { get; set; }
    public required string HtmlBody { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
