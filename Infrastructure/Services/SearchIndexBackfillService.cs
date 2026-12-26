using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

/// <summary>
/// Indexes products that have no embedding yet, in the background, so the shop can start
/// (and sell) even when the AI provider is slow or unavailable.
/// </summary>
public class SearchIndexBackfillService(IServiceScopeFactory scopeFactory,
    ILogger<SearchIndexBackfillService> logger) : BackgroundService
{
    // Stay under the embedding provider's requests-per-minute limit
    private static readonly TimeSpan DelayBetweenProducts = TimeSpan.FromSeconds(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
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
    }
}
