using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public class StockService(StoreContext context) : IStockService
{
    public Task TakeAsync(IEnumerable<OrderItem> items, IEnumerable<OrderItem>? insteadOf = null) =>
        ChangeAsync(Lines(items, -1).Concat(Lines(insteadOf ?? [], 1)), canGoNegative: false);

    public Task TakePaidAsync(IEnumerable<OrderItem> items) => ChangeAsync(Lines(items, -1), canGoNegative: true);

    public Task ReturnAsync(IEnumerable<OrderItem> items) => ChangeAsync(Lines(items, 1), canGoNegative: true);

    private static IEnumerable<Line> Lines(IEnumerable<OrderItem> items, int direction) => items.Select(x =>
        new Line(x.ItemOrdered.ProductId, x.ItemOrdered.VariantId, NameOf(x.ItemOrdered), direction * x.Quantity));

    private async Task ChangeAsync(IEnumerable<Line> lines, bool canGoNegative)
    {
        var changes = lines
            .GroupBy(x => (x.ProductId, x.VariantId))
            .Select(x => x.First() with { Change = x.Sum(line => line.Change) })
            .Where(x => x.Change != 0)
            // Every order locks rows in the same sequence, so two orders can't wait for each other forever
            .OrderBy(x => x.ProductId).ThenBy(x => x.VariantId);

        foreach (var line in changes)
        {
            var minimum = line.Change < 0 && !canGoNegative ? -line.Change : int.MinValue;

            if (!await ChangeAsync(line, minimum) && minimum > 0)
                throw new BusinessRuleException($"Sorry, there are not enough of {line.Name} left");
        }
    }

    // The check and the change are one statement, so nobody can buy the last item in between
    private async Task<bool> ChangeAsync(Line line, int minimum)
    {
        var product = context.Products.IgnoreAutoIncludes()
            .Where(x => x.Id == line.ProductId && x.QuantityInStock >= minimum);

        // An admin may have added or removed the variants since the order
        product = line.VariantId == null
            ? product.Where(x => !x.Variants.Any())
            : product.Where(x => x.Variants.Any(v => v.Id == line.VariantId));

        var changed = await product.ExecuteUpdateAsync(x =>
            x.SetProperty(p => p.QuantityInStock, p => p.QuantityInStock + line.Change));

        if (changed == 0 || line.VariantId == null) return changed > 0;

        return await context.Set<ProductVariant>()
            .Where(x => x.Id == line.VariantId && x.QuantityInStock >= minimum)
            .ExecuteUpdateAsync(x => x.SetProperty(v => v.QuantityInStock, v => v.QuantityInStock + line.Change)) > 0;
    }

    private static string NameOf(ProductItemOrdered item) =>
        item.VariantName == null ? item.ProductName : $"{item.ProductName} ({item.VariantName})";

    private sealed record Line(int ProductId, int? VariantId, string Name, int Change);
}
