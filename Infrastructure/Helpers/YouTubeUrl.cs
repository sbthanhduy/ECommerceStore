using System.Text.RegularExpressions;

namespace Infrastructure.Helpers;

public static partial class YouTubeUrl
{
    [GeneratedRegex(@"^(?:https?://)?(?:(?:www\.|m\.)?youtube(?:-nocookie)?\.com/(?:watch\?(?:[^#]*&)?v=|embed/|shorts/|live/)|youtu\.be/)(?<id>[A-Za-z0-9_-]{11})(?![A-Za-z0-9_-])",
        RegexOptions.IgnoreCase | RegexOptions.ExplicitCapture)]
    private static partial Regex Link();

    /// <summary>The id of the video, or null when this is not a link to one.</summary>
    public static string? FindId(string link)
    {
        var match = Link().Match(link.Trim());

        return match.Success ? match.Groups["id"].Value : null;
    }

    /// <summary>YouTube's player in its privacy-enhanced mode.</summary>
    public static string Player(string id) => $"https://www.youtube-nocookie.com/embed/{id}";

    public static string Still(string id) => $"https://i.ytimg.com/vi/{id}/hqdefault.jpg";
}
