using Core.Entities;
using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

/// <summary>Deletes pictures and videos that no product uses, see <see cref="ProductMedia.Release"/>.</summary>
public class UnusedMediaService(IServiceScopeFactory scopeFactory, ILogger<UnusedMediaService> logger)
    : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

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
                    logger.LogError(ex, "Unused pictures and videos not deleted, trying again later");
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
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StoreContext>();
        var photos = scope.ServiceProvider.GetRequiredService<IPhotoService>();
        var now = DateTime.UtcNow;

        var unused = await db.ProductMedia.AsNoTracking()
            .Where(x => x.ProductId == null && x.DeleteAfter <= now)
            .OrderBy(x => x.DeleteAfter)
            .Take(BatchSize)
            .ToListAsync(token);

        foreach (var media in unused)
        {
            // Another server can be doing the same, so every step also works when it was already done
            var row = db.ProductMedia.Where(x => x.Id == media.Id && x.ProductId == null);

            if (await IsOnAnOrderAsync(db, media, token))
            {
                // Kept for good, or the order would lose the picture of what was bought
                await row.ExecuteUpdateAsync(x => x.SetProperty(m => m.DeleteAfter, (DateTime?)null), token);
            }
            else if (await DeleteFileAsync(photos, media))
            {
                await row.ExecuteDeleteAsync(token);
            }
            else
            {
                // Tomorrow again, so files that can't be deleted don't hold up the others
                await row.ExecuteUpdateAsync(x => x.SetProperty(m => m.DeleteAfter, now.AddDays(1)), token);
            }
        }
    }

    private static async Task<bool> IsOnAnOrderAsync(StoreContext db, ProductMedia media, CancellationToken token)
    {
        if (media.Kind != MediaKind.Picture || media.PublicId.Length == 0) return false;

        // Orders have the address of a smaller version, which ends with the same name
        var name = $"/{media.PublicId}.";
        return await db.OrderItems.AnyAsync(x => x.ItemOrdered.PictureUrl.Contains(name), token);
    }

    private static async Task<bool> DeleteFileAsync(IPhotoService photos, ProductMedia media)
    {
        if (media.Kind == MediaKind.YouTube || media.PublicId.Length == 0) return true;

        var result = media.Kind == MediaKind.Video
            ? await photos.DeleteVideoAsync(media.PublicId)
            : await photos.DeletePhotoAsync(media.PublicId);

        return result.Error == null;
    }
}
