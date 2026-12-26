using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

/// <summary>Puts the items of orders that were never paid back in stock.</summary>
public class ExpiredOrdersService(IServiceScopeFactory scopeFactory, ILogger<ExpiredOrdersService> logger)
    : BackgroundService
{
    private const int BatchSize = 200;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await ProcessAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Expired orders not processed, trying again shortly");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down
        }
    }

    public async Task ProcessAsync(CancellationToken token = default)
    {
        List<int> orderIds;
        using (var scope = scopeFactory.CreateScope())
        {
            var now = DateTime.UtcNow;
            orderIds = await scope.ServiceProvider.GetRequiredService<StoreContext>().Orders
                .Where(x => x.PayBefore <= now)
                .OrderBy(x => x.PayBefore)
                .Select(x => x.Id)
                .Take(BatchSize)
                .ToListAsync(token);
        }

        // Every order needs an answer from Stripe, so do a few at the same time
        var options = new ParallelOptions { MaxDegreeOfParallelism = 5, CancellationToken = token };
        await Parallel.ForEachAsync(orderIds, options, async (id, _) => await CancelAsync(id));
    }

    private async Task CancelAsync(int orderId)
    {
        using var scope = scopeFactory.CreateScope();

        try
        {
            await scope.ServiceProvider.GetRequiredService<IOrderFulfilmentService>().CancelExpiredAsync(orderId);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Paid or cancelled at this very moment, or another server was faster
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Expired order {OrderId} not cancelled, trying again later", orderId);

            // Later, so orders that keep failing don't hold up the others
            var later = DateTime.UtcNow.AddMinutes(10);
            await scope.ServiceProvider.GetRequiredService<StoreContext>().Orders
                .Where(x => x.Id == orderId && x.PayBefore != null)
                .ExecuteUpdateAsync(x => x.SetProperty(o => o.PayBefore, later));
        }
    }
}
