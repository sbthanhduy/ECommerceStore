namespace Infrastructure.Helpers;

public class EmailSettings
{
    /// <summary>Leave empty to switch sending off.</summary>
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "no-reply@localhost";
    public string StoreName { get; set; } = "[Your shop]";

    /// <summary>Address of the web shop, used for the links in emails.</summary>
    public string ClientUrl { get; set; } = "https://localhost:4200";
}
