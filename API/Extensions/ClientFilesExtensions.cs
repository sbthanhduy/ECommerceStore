using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace API.Extensions;

/// <summary>Serves the web client so that browsers, proxies and CDNs download every file only once.</summary>
public static partial class ClientFilesExtensions
{
    public const string AlwaysCheck = "no-cache";
    private const string Forever = "public, max-age=31536000, immutable";
    private const string OneDay = "public, max-age=86400";

    // API responses are left out on purpose: compressing secrets over HTTPS can leak them (BREACH)
    private static readonly string[] CompressedTypes =
        ["text/html", "text/css", "text/javascript", "application/javascript", "image/svg+xml"];

    // Angular puts a hash of the content in these names, so a changed file gets a new name
    [GeneratedRegex(@"-[A-Z0-9]{8}\.(js|css|woff2?)$")]
    private static partial Regex HashedName();

    public static IServiceCollection AddClientFileCompression(this IServiceCollection services) =>
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = CompressedTypes;
        });

    public static IApplicationBuilder UseClientFiles(this IApplicationBuilder app)
    {
        app.UseResponseCompression();
        app.UseDefaultFiles();

        return app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = x => x.Context.Response.Headers[HeaderNames.CacheControl] = CacheControlFor(x.File.Name)
        });
    }

    public static string CacheControlFor(string fileName)
    {
        // The page that names all other files, an old one would keep visitors on an old version
        if (fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) return AlwaysCheck;

        return HashedName().IsMatch(fileName) ? Forever : OneDay;
    }
}
