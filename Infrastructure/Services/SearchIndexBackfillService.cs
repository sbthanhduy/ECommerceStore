using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Infrastructure.Services;

/// <summary>
/// Indexes products that have no embedding yet, in the background, so the shop can start
/// (and sell) even when the AI provider is slow or unavailable.
/// </summary>
public class SearchIndexBackfillService(IServiceScopeFactory scopeFactory, IConnectionMultiplexer redis,
    ILogger<SearchIndexBackfillService> logger) : BackgroundService
{
    // Stay under the embedding provider's requests-per-minute limit
    private static readonly TimeSpan DelayBetweenProducts = TimeSpan.FromSeconds(6);

    // Only one server at a time, or every product would be paid for several times
    private const string LockKey = "lock:search-index";
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var server = Guid.NewGuid().ToString();

        try
        {
            // The server that is busy may stop halfway, so the others wait instead of leaving it to that one
            while (!await redis.GetDatabase().LockTakeAsync(LockKey, server, LockTime))
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);

            using var scope = scopeFactory.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<StoreContext>();
            var index = scope.ServiceProvider.GetRequiredService<IProductSearchIndex>();

            var productIds = await context.Products.Select(x => x.Id).ToListAsync(stoppingToken);
            var missingIds = await index.GetMissingIdsAsync(productIds, stoppingToken);

            foreach (var id in missingIds)
            {
                var product = await context.Products.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == id, stoppingToken);
                if (product == null) continue;

                await redis.GetDatabase().LockExtendAsync(LockKey, server, LockTime);
                await index.IndexAsync(product, stoppingToken);
                await Task.Delay(DelayBetweenProducts, stoppingToken);
            }

            logger.LogInformation("Search index is up to date, {Count} products added", missingIds.Count);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; the rest is picked up on the next start
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Search index backfill stopped, it will be retried on the next start");
        }
        finally
        {
            await ReleaseLockAsync(server);
        }
    }

    // Does nothing when another server has the lock
    private async Task ReleaseLockAsync(string server)
    {
        try
        {
            await redis.GetDatabase().LockReleaseAsync(LockKey, server);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            logger.LogWarning(ex, "Search index lock not released, it expires by itself");
        }
    }
}
