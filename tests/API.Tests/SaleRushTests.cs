using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Exceptions;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

/// <summary>
/// Many customers buying at the same moment, each with their own database connection. Runs on SQLite, or on a
/// real SQL Server when TEST_SQLSERVER contains a connection string (the GitHub build does that).
/// </summary>
public sealed class SaleRushTests : IAsyncLifetime
{
    private readonly string? _sqlServer = Environment.GetEnvironmentVariable("TEST_SQLSERVER");
    private readonly string _name = "rush_" + Guid.NewGuid().ToString("N");
    private int _boots, _medium, _watch;

    private string SqliteFile => Path.Combine(Path.GetTempPath(), _name + ".db");

    private StoreContext Db()
    {
        var options = new DbContextOptionsBuilder<StoreContext>();

        if (string.IsNullOrEmpty(_sqlServer))
        {
            options.UseSqlite($"Data Source={SqliteFile};Default Timeout=60;Pooling=False");
        }
        else
        {
            var connection = new SqlConnectionStringBuilder(_sqlServer) { InitialCatalog = _name };
            options.UseSqlServer(connection.ConnectionString, sql => sql.EnableRetryOnFailure());
        }

        return new StoreContext(options.Options);
    }

    public async Task InitializeAsync()
    {
        await using var db = Db();
        if (string.IsNullOrEmpty(_sqlServer)) await db.Database.EnsureCreatedAsync();
        else await db.Database.MigrateAsync();

        var boots = NewProduct("Boots", 0);
        boots.Variants.Add(new ProductVariant { Size = "M", Price = 20m, QuantityInStock = 10 });
        boots.Variants.Add(new ProductVariant { Size = "L", Price = 30m, QuantityInStock = 7 });
        boots.UpdateFromVariants();
        var watch = NewProduct("Watch", 200);
        db.Products.AddRange(boots, watch);
        db.DeliveryMethods.Add(new DeliveryMethod
        {
            ShortName = "UPS", DeliveryTime = "1 day", Description = "Fast", Price = 5m
        });
        db.Users.AddRange(Enumerable.Range(1, 60).Select(x => $"{x}@test.com").Append("greedy@test.com")
            .Select(x => new AppUser { Id = x, UserName = x, Email = x }));
        await db.SaveChangesAsync();

        (_boots, _medium, _watch) = (boots.Id, boots.Variants[0].Id, watch.Id);
    }

    public async Task DisposeAsync()
    {
        await using var db = Db();
        await db.Database.EnsureDeletedAsync();
    }

    private static Product NewProduct(string name, int stock) => new()
    {
        Name = name, Description = name, Price = 10m, PictureUrl = "p", PicturePublicId = "", Type = "t", Brand = "b",
        QuantityInStock = stock
    };

    private static OrderItem Item(int productId, int? variantId, int quantity) => new()
    {
        Price = 10m, Quantity = quantity,
        ItemOrdered = new ProductItemOrdered
        {
            ProductId = productId, VariantId = variantId, ProductName = "Boots", PictureUrl = "p"
        }
    };

    /// <summary>Returns whether the customer got the items.</summary>
    private Task<bool> Buy(int customer, params OrderItem[] items) =>
        Buy($"{customer}@test.com", $"pi_{customer}", items);

    private async Task<bool> Buy(string email, string intent, OrderItem[] items)
    {
        await using var db = Db();
        var unit = new UnitOfWork(db);
        unit.Repository<Order>().Add(new Order
        {
            BuyerId = email, BuyerEmail = email, PaymentIntentId = intent, OrderItems = [.. items],
            DeliveryMethod = await db.DeliveryMethods.FirstAsync(),
            ShippingAddress = new ShippingAddress
            {
                Name = "n", Line1 = "l", City = "c", State = "s", PostalCode = "p", Country = "VN"
            },
            StockReserved = true, PayBefore = DateTime.UtcNow.AddMinutes(15)
        });

        try
        {
            await unit.Complete(async () =>
            {
                await new StockService(db).TakeAsync(items);
                await new SaleLimitService(db).CheckAsync(email, intent, [.. items.Select(x => new CartItem
                {
                    ProductId = x.ItemOrdered.ProductId, Quantity = x.Quantity, ProductName = "", PictureUrl = "",
                    Brand = "", Type = ""
                })]);
            });
            return true;
        }
        catch (BusinessRuleException)
        {
            return false;
        }
    }

    private static Task<bool[]> AtTheSameTime(int customers, Func<int, Task<bool>> buy) =>
        Task.WhenAll(Enumerable.Range(1, customers).Select(x => Task.Run(() => buy(x))));

    [Fact]
    public async Task Only_as_many_customers_as_there_are_items_get_one()
    {
        var results = await AtTheSameTime(60, x => Buy(x, Item(_boots, _medium, 1)));

        Assert.Equal(10, results.Count(x => x));

        await using var db = Db();
        var boots = await db.Products.SingleAsync(x => x.Id == _boots);
        Assert.Equal([0, 7], boots.Variants.OrderBy(x => x.Id).Select(x => x.QuantityInStock));
        Assert.Equal(7, boots.QuantityInStock);
        Assert.Equal(10, await db.Orders.CountAsync());
    }

    [Fact]
    public async Task Orders_with_the_same_products_do_not_block_each_other()
    {
        // Half of the customers have the products in the opposite order in their cart
        var results = await AtTheSameTime(20, x => x % 2 == 0
            ? Buy(x, Item(_watch, null, 3), Item(_boots, _medium, 1))
            : Buy(x, Item(_boots, _medium, 1), Item(_watch, null, 3)));

        Assert.Equal(10, results.Count(x => x));

        await using var db = Db();
        // Whoever didn't get the boots didn't lose any watches either
        Assert.Equal(200 - 10 * 3, (await db.Products.SingleAsync(x => x.Id == _watch)).QuantityInStock);
    }

    [Fact]
    public async Task One_customer_cannot_pass_the_sale_limit_with_many_tabs()
    {
        await using (var db = Db())
        {
            var watch = await db.Products.SingleAsync(x => x.Id == _watch);
            (watch.SalePrice, watch.SaleLimit) = (5m, 2);
            (watch.SaleStartsAt, watch.SaleEndsAt) = (DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(1));
            await db.SaveChangesAsync();
        }

        var results = await AtTheSameTime(12, x => Buy("greedy@test.com", $"pi_{x}", [Item(_watch, null, 1)]));

        Assert.Equal(2, results.Count(x => x));

        await using var check = Db();
        Assert.Equal(198, (await check.Products.SingleAsync(x => x.Id == _watch)).QuantityInStock);
    }

    [Fact]
    public async Task Double_clicked_order_is_created_once()
    {
        var results = await AtTheSameTime(5, async _ =>
        {
            try
            {
                return await Buy(1, Item(_watch, null, 1));
            }
            catch (DbUpdateException)
            {
                return false;
            }
        });

        Assert.Single(results, x => x);

        await using var db = Db();
        Assert.Equal(199, (await db.Products.SingleAsync(x => x.Id == _watch)).QuantityInStock);
    }
}
