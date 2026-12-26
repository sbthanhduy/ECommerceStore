using System.Text;
using Core.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace API.RequestHelpers;

[AttributeUsage(AttributeTargets.All)]
public class CacheAttribute(int timeToLiveSeconds) : Attribute, IAsyncActionFilter
{
    /// <summary>For pages that also contain something about the customer: only visitors get the saved copy.</summary>
    public bool AnonymousOnly { get; set; }

    // Shared by many keys, so visitors with made-up queries can't fill the memory with locks
    private static readonly SemaphoreSlim[] Locks =
        Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1)).ToArray();

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (AnonymousOnly && context.HttpContext.User.Identity?.IsAuthenticated == true)
        {
            await next();
            return;
        }

        var cacheService = context.HttpContext.RequestServices
            .GetRequiredService<IResponseCacheService>();

        var cacheKey = GenerateCacheKeyFromRequest(context.HttpContext.Request);

        if (await UseCachedResponse(context, cacheService, cacheKey)) return;

        // When a popular page leaves the cache, one request fetches it again and the others wait for that,
        // instead of all of them asking the database at once
        var pageLock = Locks[(uint)cacheKey.GetHashCode() % Locks.Length];
        await pageLock.WaitAsync(context.HttpContext.RequestAborted);

        try
        {
            if (await UseCachedResponse(context, cacheService, cacheKey)) return;

            await RunAndCache(next, cacheService, cacheKey);
        }
        finally
        {
            pageLock.Release();
        }
    }

    private static async Task<bool> UseCachedResponse(ActionExecutingContext context,
        IResponseCacheService cacheService, string cacheKey)
    {
        var cachedResponse = await cacheService.GetCachedResponseAsync(cacheKey);

        if (string.IsNullOrEmpty(cachedResponse)) return false;

        context.Result = new ContentResult
        {
            Content = cachedResponse,
            ContentType = "application/json",
            StatusCode = 200
        };

        return true;
    }

    private async Task RunAndCache(ActionExecutionDelegate next, IResponseCacheService cacheService, string cacheKey)
    {
        var executedContext = await next();

        // "return product;" gives a plain ObjectResult, "return Ok(product);" an OkObjectResult
        if (executedContext.Result is ObjectResult { StatusCode: null or StatusCodes.Status200OK } okObjectResult)
        {
            if (okObjectResult.Value != null)
            {
                await cacheService.CacheResponseAsync(cacheKey, okObjectResult.Value, 
                    TimeSpan.FromSeconds(timeToLiveSeconds));
            }
        }
    }

    private string GenerateCacheKeyFromRequest(HttpRequest request)
    {
        var keyBuilder = new StringBuilder();

        keyBuilder.Append($"{request.Path}");

        foreach (var (key, value) in request.Query.OrderBy(x => x.Key))
        {
            // Escaped, so one query can't be crafted to share a cache key with another
            keyBuilder.Append($"|{Uri.EscapeDataString(key)}-{Uri.EscapeDataString(value.ToString())}");
        }

        return keyBuilder.ToString();
    }
}
