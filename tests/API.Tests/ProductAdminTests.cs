using System.Text.Json;
using System.Net.Http.Json;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace API.Tests;

public sealed class ProductAdminTests : ProductApiTests
{
    private static MultipartFormDataContent Form(string stock) => new()
    {
        { new StringContent("New name"), "Name" }, { new StringContent("d"), "Description" },
        { new StringContent("12.50"), "Price" }, { new StringContent("t"), "Type" },
        { new StringContent("b"), "Brand" }, { new StringContent(stock), "QuantityInStock" }
    };

    [Theory]
    [InlineData("POST", "/api/products", null, HttpStatusCode.Unauthorized)]
    [InlineData("PUT", "/api/products/1", null, HttpStatusCode.Unauthorized)]
    [InlineData("DELETE", "/api/products/1", null, HttpStatusCode.Unauthorized)]
    [InlineData("DELETE", "/api/products/1", "Customer", HttpStatusCode.Forbidden)]
    [InlineData("DELETE", "/api/products/1", "Admin", HttpStatusCode.NoContent)]
    public async Task Only_admins_can_change_products(string method, string url, string? role, HttpStatusCode expected)
    {
        var response = await Send(new HttpMethod(method), url, role, method == "DELETE" ? null : Form("1"));

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Product_can_be_updated_without_a_new_picture_and_set_to_sold_out()
    {
        var response = await Send(HttpMethod.Put, "/api/products/1", "Admin", Form("0"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        await using var db = Store.Db();
        var product = await db.Products.SingleAsync(x => x.Id == 1);
        Assert.Equal(("New name", "p", 0), (product.Name, product.PictureUrl, product.QuantityInStock));
    }

    [Fact]
    public async Task Stock_edited_from_an_outdated_form_is_refused()
    {
        var form = Form("12");
        form.Add(new StringContent("11"), "OriginalQuantityInStock"); // it is 10 by now

        Assert.Equal(HttpStatusCode.Conflict,
            (await Send(HttpMethod.Put, "/api/products/1", "Admin", form)).StatusCode);
    }

    [Fact]
    public async Task Other_changes_can_be_saved_while_the_product_is_selling()
    {
        var form = Form("11");
        form.Add(new StringContent("11"), "OriginalQuantityInStock"); // one was sold since, the admin didn't touch it

        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(HttpMethod.Put, "/api/products/1", "Admin", form)).StatusCode);

        await using var db = Store.Db();
        var product = await db.Products.SingleAsync(x => x.Id == 1);
        Assert.Equal(("New name", 10), (product.Name, product.QuantityInStock));
    }

    private Task<HttpResponseMessage> SaveSale(object sale, string? role = "Admin") =>
        Send(HttpMethod.Put, "/api/admin/sales/1", role, JsonContent.Create(sale));

    private static object Sale(decimal? price, int startsInHours = -1, int endsInHours = 1, int? limit = null) => new
    {
        salePrice = price, limit,
        startsAt = DateTimeOffset.UtcNow.AddHours(startsInHours), endsAt = DateTimeOffset.UtcNow.AddHours(endsInHours)
    };

    [Fact]
    public async Task Only_admins_can_see_and_change_sales()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await SaveSale(Sale(5), role: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveSale(Sale(5), role: "Customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Send(HttpMethod.Get, "/api/admin/sales", "Customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Send(HttpMethod.Delete, "/api/admin/sales/1", "Customer")).StatusCode);
    }

    [Fact]
    public async Task Customers_see_a_sale_only_while_it_is_running()
    {
        async Task<JsonElement> Product() => (await Client.GetFromJsonAsync<JsonElement>("/api/products/1"));
        async Task<string?> Status() => (await (await Send(HttpMethod.Get, "/api/admin/sales", "Admin"))
            .Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().SingleOrDefault() is
            { ValueKind: JsonValueKind.Object } sale ? sale.GetProperty("status").GetString() : null;

        Assert.Equal(HttpStatusCode.OK, (await SaveSale(Sale(12.5m, startsInHours: 1, endsInHours: 2))).StatusCode);
        Assert.Equal("Scheduled", await Status());
        Assert.Equal(JsonValueKind.Null, (await Product()).GetProperty("salePrice").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await Product()).GetProperty("saleEndsAt").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await SaveSale(Sale(12.5m, limit: 2))).StatusCode);
        Assert.Equal("Running", await Status());
        var product = await Product();
        Assert.Equal((19.99m, 12.5m, 2), (product.GetProperty("price").GetDecimal(),
            product.GetProperty("salePrice").GetDecimal(), product.GetProperty("saleLimit").GetInt32()));
        Assert.EndsWith("Z", product.GetProperty("saleEndsAt").GetString(), StringComparison.Ordinal);

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/admin/sales/1", "Admin")).StatusCode);
        Assert.Null(await Status());
        Assert.Equal(JsonValueKind.Null, (await Product()).GetProperty("salePrice").ValueKind);
    }

    [Fact]
    public async Task Sales_that_make_no_sense_are_refused()
    {
        foreach (var sale in new[]
        {
            Sale(null), Sale(0), Sale(-1), Sale(1.005m), Sale(19.99m), Sale(30), Sale(5, limit: 0),
            Sale(5, startsInHours: 2, endsInHours: 1), Sale(5, startsInHours: -3, endsInHours: -2),
            new { salePrice = 5m }
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveSale(sale)).StatusCode);
        }

        await using var db = Store.Db();
        Assert.Null((await db.Products.SingleAsync(x => x.Id == 1)).SaleEndsAt);
    }

    [Fact]
    public async Task Editing_a_product_keeps_its_sale_and_the_price_above_it()
    {
        await SaveSale(Sale(12.5m, limit: 2));

        // The form asks for 12.50, the same as the sale price
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send(HttpMethod.Put, "/api/products/1", "Admin", Form("5"))).StatusCode);

        await SaveSale(Sale(10, limit: 2));
        Assert.Equal(HttpStatusCode.NoContent,
            (await Send(HttpMethod.Put, "/api/products/1", "Admin", Form("5"))).StatusCode);

        await using var db = Store.Db();
        var product = await db.Products.SingleAsync(x => x.Id == 1);
        Assert.Equal((12.5m, 10m, 2), (product.Price, product.SalePrice, product.SaleLimit));
    }

    [Fact]
    public async Task Variants_can_be_added_changed_and_removed()
    {
        async Task<HttpStatusCode> Save(params (string Name, string Value)[] variants)
        {
            var form = Form("99");
            foreach (var (name, value) in variants) form.Add(new StringContent(value), $"variants{name}");
            return (await Send(HttpMethod.Put, "/api/products/1", "Admin", form)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.NoContent, await Save(
            ("[0].size", "M"), ("[0].price", "20"), ("[0].quantityInStock", "4"),
            ("[1].size", "L"), ("[1].price", "25.50"), ("[1].quantityInStock", "6")));

        int large;
        await using (var db = Store.Db())
        {
            var product = await db.Products.SingleAsync(x => x.Id == 1);
            Assert.Equal((20m, 10), (product.Price, product.QuantityInStock));
            large = product.Variants.Single(x => x.Size == "L").Id;
        }

        Assert.Equal(HttpStatusCode.Conflict, await Save(("[0].id", $"{large}"), ("[0].size", "L"),
            ("[0].price", "30"), ("[0].quantityInStock", "9"), ("[0].originalQuantityInStock", "7")));
        Assert.Equal(HttpStatusCode.BadRequest, await Save(("[0].price", "30"), ("[0].quantityInStock", "9")));
        Assert.Equal(HttpStatusCode.NoContent, await Save(("[0].id", $"{large}"), ("[0].size", "L"),
            ("[0].colour", "Red"), ("[0].price", "30"), ("[0].quantityInStock", "9")));

        await using (var db = Store.Db())
        {
            var product = await db.Products.SingleAsync(x => x.Id == 1);
            var variant = Assert.Single(product.Variants);
            Assert.Equal((large, "L / Red", 30m), (variant.Id, variant.Name, product.Price));
            Assert.Equal(1, await db.Set<Core.Entities.ProductVariant>().CountAsync());
        }

        Assert.Contains("L / Red", await Client.GetStringAsync("/api/products/1"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Creating_a_product_requires_a_picture()
    {
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Send(HttpMethod.Post, "/api/products", "Admin", Form("1"))).StatusCode);
    }

    [Fact]
    public async Task Negative_page_index_does_not_crash()
    {
        Assert.Equal(HttpStatusCode.OK,
            (await Send(HttpMethod.Get, "/api/products?pageIndex=-3&sort=name", null)).StatusCode);
    }
}
