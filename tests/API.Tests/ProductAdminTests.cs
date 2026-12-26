using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using API.Controllers;
using API.Middleware;
using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace API.Tests;

/// <summary>Sends real HTTP requests, so authorization and form binding are covered too.</summary>
public sealed class ProductAdminTests : IAsyncLifetime
{
    private readonly StoreFixture _store = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(ProductsController).Assembly);
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, RoleHeaderAuth>("test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddScoped(_ => _store.Db());
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddSingleton(Substitute.For<IPhotoService>());
        builder.Services.AddSingleton(Substitute.For<IProductSearchIndex>());
        builder.Services.AddSingleton(Substitute.For<IResponseCacheService>());

        _app = builder.Build();
        _app.UseMiddleware<ExceptionMiddleware>();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _store.Dispose();
    }

    private Task<HttpResponseMessage> Send(HttpMethod method, string url, string? role, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (role != null) request.Headers.Add("X-Role", role);
        return _client.SendAsync(request);
    }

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
        await using var db = _store.Db();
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

        await using var db = _store.Db();
        var product = await db.Products.SingleAsync(x => x.Id == 1);
        Assert.Equal(("New name", 10), (product.Name, product.QuantityInStock));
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
        await using (var db = _store.Db())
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

        await using (var db = _store.Db())
        {
            var product = await db.Products.SingleAsync(x => x.Id == 1);
            var variant = Assert.Single(product.Variants);
            Assert.Equal((large, "L / Red", 30m), (variant.Id, variant.Name, product.Price));
            Assert.Equal(1, await db.Set<Core.Entities.ProductVariant>().CountAsync());
        }

        Assert.Contains("L / Red", await _client.GetStringAsync("/api/products/1"), StringComparison.Ordinal);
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

    private sealed class RoleHeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Role", out var role)) return Task.FromResult(AuthenticateResult.NoResult());

            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, role.ToString())], "test");
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), "test")));
        }
    }
}
