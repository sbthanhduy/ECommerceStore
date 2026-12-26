using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public class SaleLimitService(StoreContext context) : ISaleLimitService
{
    public async Task CheckAsync(string buyerEmail, string? paymentIntentId, IReadOnlyCollection<CartItem> items)
    {
        var now = DateTime.UtcNow;
        var productIds = items.Select(x => x.ProductId).Distinct().ToList();

        var sales = await context.Products.IgnoreAutoIncludes()
            .Where(x => productIds.Contains(x.Id) && x.SaleLimit != null && x.SalePrice != null &&
                x.SaleStartsAt <= now && now < x.SaleEndsAt)
            .Select(x => new { x.Id, x.Name, x.SaleStartsAt, x.SaleLimit })
            .ToListAsync();

        foreach (var sale in sales)
        {
            var alreadyOrdered = await context.Orders
                .Where(x => x.BuyerEmail == buyerEmail && x.PaymentIntentId != paymentIntentId &&
                    x.OrderDate >= sale.SaleStartsAt &&
                    x.Status != OrderStatus.Cancelled && x.Status != OrderStatus.Refunded)
                .SelectMany(x => x.OrderItems)
                .Where(x => x.ItemOrdered.ProductId == sale.Id)
                .SumAsync(x => x.Quantity);

            var wanted = items.Where(x => x.ProductId == sale.Id).Sum(x => (long)x.Quantity);

            if (alreadyOrdered + wanted <= sale.SaleLimit) continue;

            var message = $"You can buy at most {sale.SaleLimit} of {sale.Name} during the sale";
            throw new BusinessRuleException(
                alreadyOrdered > 0 ? $"{message}, and you already ordered {alreadyOrdered}" : message);
        }
    }
}
