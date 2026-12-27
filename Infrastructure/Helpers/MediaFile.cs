using System.Text;
using Core.Entities;

namespace Infrastructure.Helpers;

public static class MediaFile
{
    public const int MaxPictureMegabytes = 10;

    /// <summary>Cloudinary's free plan can't convert larger videos.</summary>
    public const int MaxVideoMegabytes = 40;

    // Pictures of phones that are stored in the same kind of file as an MP4 video
    private static readonly string[] PictureBrands =
        ["heic", "heix", "heim", "heis", "hevc", "hevx", "mif1", "msf1", "avif", "avis"];

    /// <summary>Looks at the content, because a file can have any name. Null when the shop can't use it.</summary>
    public static async Task<MediaKind?> FindKindAsync(Stream stream)
    {
        var start = new byte[12];
        var length = await stream.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false);
        if (length < start.Length) return null;

        var text = Encoding.Latin1.GetString(start);

        if (text.StartsWith("\u00FF\u00D8\u00FF", StringComparison.Ordinal) ||
            text.StartsWith("\u0089PNG\r\n\u001A\n", StringComparison.Ordinal) ||
            (text.StartsWith("RIFF", StringComparison.Ordinal) && text.EndsWith("WEBP", StringComparison.Ordinal)))
        {
            return MediaKind.Picture;
        }

        return text[4..8] == "ftyp" && !PictureBrands.Contains(text[8..]) ? MediaKind.Video : null;
    }
}
