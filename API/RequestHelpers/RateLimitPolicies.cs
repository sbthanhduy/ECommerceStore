using System.Threading.RateLimiting;

namespace API.RequestHelpers;

public static class RateLimitPolicies
{
    /// <summary>Endpoints worth guessing against: passwords and voucher codes.</summary>
    public const string Sensitive = "sensitive";

    /// <summary>Endpoints where every call costs money at the AI provider.</summary>
    public const string Ai = "ai";

    public static IServiceCollection AddStoreRateLimits(this IServiceCollection services)
    {
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // The app renews logins by itself. That can't be guessed, and many phones share one address.
            options.AddPolicy(Sensitive, context => context.Request.Path.StartsWithSegments("/api/refresh")
                ? RateLimitPartition.GetNoLimiter("refresh")
                : PerMinute(context, "RateLimits:SensitivePerMinute", 20));
            options.AddPolicy(Ai, context => PerMinute(context, "RateLimits:AiPerMinute", 15));
        });
    }

    private static RateLimitPartition<string> PerMinute(HttpContext context, string setting, int defaultLimit)
    {
        // Counted per visitor address, and by every server on its own
        var limit = context.RequestServices.GetRequiredService<IConfiguration>().GetValue(setting, defaultLimit);

        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) });
    }
}
