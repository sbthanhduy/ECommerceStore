namespace Infrastructure.Helpers;

/// <summary>
/// Cloudinary makes another version of an uploaded file when the wanted size is part of its address, and keeps it
/// for the next visitor. Files from elsewhere, like the pictures of the example products, have only one version.
/// </summary>
public static class CloudinaryUrls
{
    /// <summary>
    /// The version of a video that every browser can play. It is prepared right after the upload, and only used
    /// when the address has exactly the same text.
    /// </summary>
    public const string VideoVersion = "c_limit,h_1280,w_1280/q_auto/vc_h264";

    private const string UploadFolder = "/upload/";

    /// <summary>At most this wide and high, in the best format for the browser that asks for it.</summary>
    public static string Picture(string url, int size) => Version(url, $"c_limit,h_{size},w_{size}/f_auto/q_auto");

    public static string Video(string url) => WithExtension(Version(url, VideoVersion), ".mp4");

    /// <summary>A picture from the middle of a video.</summary>
    public static string Still(string url, int size) =>
        WithExtension(Version(url, $"c_limit,h_{size},w_{size}/q_auto"), ".jpg");

    private static string Version(string url, string version)
    {
        if (!IsCloudinary(url)) return url;

        var position = url.IndexOf(UploadFolder, StringComparison.Ordinal) + UploadFolder.Length;
        return $"{url[..position]}{version}/{url[position..]}";
    }

    private static string WithExtension(string url, string extension) =>
        IsCloudinary(url) ? Path.ChangeExtension(url, extension) : url;

    private static bool IsCloudinary(string url) =>
        url.StartsWith("https://res.cloudinary.com/", StringComparison.Ordinal) &&
        url.Contains(UploadFolder, StringComparison.Ordinal);
}
