using System.Net.Http.Json;
using System.Text.Json;
using Core.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

/// <summary>What the home page and the shop page ask for.</summary>
public sealed class ProductListTests : ProductApiTests
{
    private async Task Fill(params Product[] products)
    {
        await using var db = Store.Db();
        await db.Products.ExecuteDeleteAsync();
        db.Products.AddRange(products);
        await db.SaveChangesAsync();
    }

    private static Product New(int id, string name, string type = "Bags", string brand = "Acme", int stock = 1) => new()
    {
        Id = id, Name = name, Description = "", Price = 10, PictureUrl = $"/{id}.png", PicturePublicId = "",
        Type = type, Brand = brand, QuantityInStock = stock
    };

    private static Product OnSale(Product product, int startsInDays, int endsInDays)
    {
        product.SalePrice = 8;
        product.SaleStartsAt = DateTime.UtcNow.AddDays(startsInDays);
        product.SaleEndsAt = DateTime.UtcNow.AddDays(endsInDays);
        return product;
    }

    private async Task<string> Names(string query)
    {
        var page = await Client.GetFromJsonAsync<JsonElement>("/api/products?" + query);
        var names = page.GetProperty("data").EnumerateArray().Select(x => x.GetProperty("name").GetString()).ToList();
        Assert.Equal(names.Count, page.GetProperty("count").GetInt32());
        return string.Join(", ", names);
    }

    [Fact]
    public async Task The_sale_page_only_has_products_whose_sale_is_running()
    {
        await Fill(New(1, "Regular"), OnSale(New(2, "Running"), -1, 1), OnSale(New(3, "Scheduled"), 1, 2),
            OnSale(New(4, "Ended"), -2, -1), OnSale(New(5, "Running boots", "Footwear"), -1, 1));

        Assert.Equal("Running, Running boots", await Names("onSale=true"));
        Assert.Equal("Running boots", await Names("onSale=true&types=Footwear"));
        Assert.Equal("Ended, Regular, Running, Running boots, Scheduled", await Names("onSale=false"));
    }

    [Fact]
    public async Task Search_also_finds_the_type_and_the_brand()
    {
        await Fill(New(1, "City tote"), New(2, "Belt bag", "Accessories"), New(3, "Boots", "Footwear", "Bagley"),
            New(4, "Scarf", "Accessories"));

        Assert.Equal("Belt bag, Boots, City tote", await Names("search=BAG"));
        Assert.Equal("Belt bag", await Names("search=bag&types=Accessories"));
        Assert.Equal("", await Names("search=laptop"));
    }

    [Fact]
    public async Task Newest_products_come_first_when_the_shop_asks_for_it()
    {
        await Fill(New(1, "Clutch"), New(3, "Belt"), New(2, "Tote"));

        Assert.Equal("Belt, Tote, Clutch", await Names("sort=newest"));
        Assert.Equal("Belt, Clutch, Tote", await Names("sort=name"));
    }

    [Fact]
    public async Task Categories_have_the_picture_of_their_newest_product_that_is_in_stock()
    {
        await Fill(New(1, "Tote"), New(2, "Clutch"), New(3, "Backpack", stock: 0), New(4, "Boots", "Footwear", stock: 0),
            New(5, "Aviators", "Eyewear"));

        var categories = await Client.GetFromJsonAsync<JsonElement>("/api/products/categories");

        Assert.Equal(["Bags 3 /2.png", "Eyewear 1 /5.png", "Footwear 1 /4.png"], categories.EnumerateArray().Select(x =>
            $"{x.GetProperty("name")} {x.GetProperty("count")} {x.GetProperty("pictureUrl")}"));
    }
}
