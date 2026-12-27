namespace Core.Entities;

public enum MediaKind
{
    Picture,
    Video,
    YouTube
}

/// <summary>A picture or video on the page of a product.</summary>
public class ProductMedia : BaseEntity
{
    /// <summary>Null while no product uses it, see <see cref="Release"/>.</summary>
    public int? ProductId { get; set; }

    public MediaKind Kind { get; set; }

    /// <summary>The uploaded file, or the player of a YouTube video.</summary>
    public required string Url { get; set; }

    /// <summary>
    /// Its id at Cloudinary or YouTube. Empty for the example products, whose pictures are part of the website.
    /// </summary>
    public string PublicId { get; set; } = "";

    /// <summary>Length of a video. Not known for YouTube.</summary>
    public int? Seconds { get; set; }

    /// <summary>What it shows, also for customers who can't see it.</summary>
    public string Caption { get; set; } = "";

    /// <summary>Only shown for this colour of the product. Empty means for all of them.</summary>
    public string Colour { get; set; } = "";

    public int Position { get; set; }

    /// <summary>When the file is deleted. Only set while no product uses it.</summary>
    public DateTime? DeleteAfter { get; set; }

    /// <summary>
    /// For a new upload, and for media removed from a product. The file stays for a day, so an admin has time to save
    /// the product, and pages that are open or cached keep their pictures.
    /// </summary>
    public void Release(DateTime utcNow)
    {
        ProductId = null;
        DeleteAfter = utcNow.AddDays(1);
    }
}
