using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Core.Entities;
using Infrastructure.Data;
using Xunit;

namespace API.Tests;

/// <summary>Needs a real SQL Server: set TEST_SQLSERVER to a connection string, like the GitHub build does.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public static string? Server => Environment.GetEnvironmentVariable("TEST_SQLSERVER");

    public SqlServerFactAttribute()
    {
        if (string.IsNullOrEmpty(Server)) Skip = "TEST_SQLSERVER is not set";
    }
}

/// <summary>Updates a database that already has orders, like the one of a running shop.</summary>
public sealed class MigrationTests
{
    // Entity Framework refuses to update the database otherwise, so the shop would not start
    [Fact]
    public void Every_change_to_the_entities_has_a_migration()
    {
        using var db = new StoreContext(new DbContextOptionsBuilder<StoreContext>().UseSqlServer("Server=none").Options);

        Assert.False(db.Database.HasPendingModelChanges());
    }

    /// <summary>Fills the database of an older version of the shop, updates it, and checks the result.</summary>
    private static async Task Update(string olderVersion, string sql, Func<StoreContext, Task> check)
    {
        var connection = new SqlConnectionStringBuilder(SqlServerFactAttribute.Server)
        {
            InitialCatalog = "migration_" + Guid.NewGuid().ToString("N")
        };
        await using var db = new StoreContext(
            new DbContextOptionsBuilder<StoreContext>().UseSqlServer(connection.ConnectionString).Options);

        try
        {
            await db.GetService<IMigrator>().MigrateAsync(olderVersion);
            await db.Database.ExecuteSqlRawAsync(sql);
            await db.Database.MigrateAsync();
            await check(db);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [SqlServerFact]
    public Task Existing_products_keep_their_picture() => Update("OrderRecords", """
        INSERT INTO Products (Name, Description, Price, PictureUrl, PicturePublicId, Type, Brand, QuantityInStock)
        VALUES ('Boots', 'd', 1, 'https://res.cloudinary.com/x/image/upload/v1/boots.png', 'boots', 't', 'b', 1),
               ('Hat', 'd', 1, '/images/products/hat.png', '', 't', 'b', 1);
        """, async db =>
    {
        var media = await db.ProductMedia.OrderBy(x => x.ProductId)
            .Select(x => new { x.Kind, x.Url, x.PublicId, x.DeleteAfter, Used = x.ProductId != null }).ToListAsync();
        Assert.Equal([
            new
            {
                Kind = MediaKind.Picture, Url = "https://res.cloudinary.com/x/image/upload/v1/boots.png",
                PublicId = "boots", DeleteAfter = (DateTime?)null, Used = true
            },
            new
            {
                Kind = MediaKind.Picture, Url = "/images/products/hat.png", PublicId = "",
                DeleteAfter = (DateTime?)null, Used = true
            }
        ], media);

        // Without its product a file is on its own, instead of blocking the deletion
        await db.Products.ExecuteDeleteAsync();
        Assert.Equal(2, await db.ProductMedia.CountAsync(x => x.ProductId == null));
    });

    [SqlServerFact]
    public Task Existing_products_with_a_video_are_marked() => Update("ProductMedia", """
        INSERT INTO Products (Name, Description, Price, PictureUrl, PicturePublicId, Type, Brand, QuantityInStock)
        VALUES ('Boots', 'd', 1, 'p', '', 't', 'b', 1), ('Hat', 'd', 1, 'p', '', 't', 'b', 1);

        INSERT INTO ProductMedia (ProductId, Kind, Url, PublicId, Caption, Colour, Position)
        SELECT Id, 'Picture', 'p', '', '', '', 0 FROM Products
        UNION ALL SELECT Id, 'YouTube', 'v', '', '', '', 1 FROM Products WHERE Name = 'Boots';
        """, async db => Assert.Equal(["Boots"],
            await db.Products.Where(x => x.HasVideo).Select(x => x.Name).ToListAsync()));

    [SqlServerFact]
    public Task Existing_orders_get_their_delivery_price_currency_and_account() => Update("ListIndexes", """
        INSERT INTO AspNetUsers (Id, UserName, NormalizedUserName, Email, NormalizedEmail, EmailConfirmed,
            PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
        VALUES ('anna', 'Anna@test.com', 'ANNA@TEST.COM', 'Anna@test.com', 'ANNA@TEST.COM', 1, 0, 0, 1, 0);

        INSERT INTO DeliveryMethods (ShortName, DeliveryTime, Description, Price)
        VALUES ('UPS', '1 day', 'Fast', 5.99), ('Post', '5 days', 'Slow', 2);

        INSERT INTO Orders (BuyerEmail, OrderDate, DeliveryMethodId, Subtotal, Discount, Status, PaymentIntentId,
            RefundedAmount, StockReserved, TaxAmount, TaxIncluded, TaxPercent, ShippingAddress_Name,
            ShippingAddress_Line1, ShippingAddress_City, ShippingAddress_State, ShippingAddress_PostalCode,
            ShippingAddress_Country)
        SELECT x.Email, '2026-12-01', d.Id, 20, 0, 'Delivered', x.Email, 0, 1, 0, 1, 8, 'n', 'l', 'c', 's', 'p', 'VN'
        FROM (VALUES ('anna@test.com', 'UPS'), ('gone@test.com', 'Post')) x (Email, Method)
        JOIN DeliveryMethods d ON d.ShortName = x.Method;
        """, async db =>
    {
        var orders = await db.Orders.OrderBy(x => x.BuyerEmail)
            .Select(x => new { x.BuyerId, x.ShippingPrice, x.Currency }).ToListAsync();
        Assert.Equal([
            new { BuyerId = (string?)"anna", ShippingPrice = 5.99m, Currency = "USD" },
            new { BuyerId = (string?)null, ShippingPrice = 2m, Currency = "USD" }
        ], orders);

        await Assert.ThrowsAsync<SqlException>(() => db.DeliveryMethods.ExecuteDeleteAsync());
        Assert.Equal(2, await db.Orders.CountAsync());
    });
}
