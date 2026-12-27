using System.ComponentModel.DataAnnotations;

namespace API.DTOs;

/// <summary>An uploaded picture or video, in the place it gets on the product.</summary>
public class ProductMediaDto
{
    public int Id { get; set; }

    [StringLength(200)]
    public string? Caption { get; set; }

    [StringLength(50)]
    public string? Colour { get; set; }
}

public class YouTubeLinkDto
{
    [Required, StringLength(500)]
    public string Url { get; set; } = string.Empty;
}

/// <param name="Kind">Picture, Video or YouTube.</param>
/// <param name="PictureUrl">The picture, or a still of the video, in the size of the product page.</param>
/// <param name="VideoUrl">The file of a video, or the player of a YouTube video.</param>
public record ProductMediaViewDto(int Id, string Kind, string PictureUrl, string ThumbnailUrl, string LargeUrl,
    string? VideoUrl, int? Seconds, string Caption, string Colour);
