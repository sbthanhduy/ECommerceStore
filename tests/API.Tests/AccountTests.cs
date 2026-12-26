using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using API.Controllers;
using API.Middleware;
using API.RequestHelpers;
using Core.Entities;
using Core.Interfaces;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace API.Tests;

/// <summary>Registers and logs in over HTTP with the real Identity setup.</summary>
public sealed partial class AccountTests : IAsyncLifetime
{
    private const string Password = "Pa$$w0rd";
    private readonly StoreFixture _store = new();
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        // Development also checks that no service outlives the database connection it uses
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(AccountController).Assembly);
        builder.Services.AddScoped(_ => _store.Db());
        builder.Services.AddAuthorization();
        builder.Services.AddIdentityApiEndpoints<AppUser>().AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<StoreContext>();
        builder.Services.AddStoreRateLimits();
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddSingleton(StoreFixture.Emails);
        builder.Services.AddSingleton<IEmailSender<AppUser>, IdentityEmailSender>();
        builder.Services.AddSingleton(Substitute.For<ICartService>());
        builder.Services.AddSingleton(Substitute.For<IPaymentService>());
        builder.Services.AddSingleton(Substitute.For<IOrderFulfilmentService>());

        _app = builder.Build();
        _app.UseMiddleware<ExceptionMiddleware>();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.UseRateLimiter();
        _app.MapControllers();
        _app.MapGroup("api").MapIdentityApi<AppUser>();
        await _app.StartAsync();
        _client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        _store.Dispose();
    }

    private Task<HttpResponseMessage> Post(string url, object body) => _client.PostAsJsonAsync($"/api/{url}", body);

    private async Task<HttpStatusCode> LogIn(string password)
    {
        var response = await Post("login", new { email = StoreFixture.Email, password });
        if (response.IsSuccessStatusCode)
        {
            var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return response.StatusCode;
    }

    private async Task Register()
    {
        var response = await Post("account/register",
            new { firstName = "<i>Anna</i>", lastName = "Berg", email = StoreFixture.Email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<string> LinkParameter(string name)
    {
        var html = WebUtility.HtmlDecode((await _store.Outbox())[^1].HtmlBody);
        var query = new Uri(Link().Match(html).Groups[1].Value).Query;
        return System.Web.HttpUtility.ParseQueryString(query)[name]!;
    }

    [GeneratedRegex("href=\"([^\"]+)\"")]
    private static partial Regex Link();

    [Fact]
    public async Task New_customer_confirms_their_email()
    {
        await Register();
        Assert.Contains("&lt;i&gt;Anna", (await _store.Outbox())[0].HtmlBody, StringComparison.Ordinal);

        var userId = await LinkParameter("userId");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Post("account/confirm-email", new { userId, code = "not a code!" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await Post("account/confirm-email", new { userId, code = await LinkParameter("code") })).StatusCode);

        await LogIn(Password);
        var info = await _client.GetFromJsonAsync<JsonElement>("/api/account/user-info");
        Assert.True(info.GetProperty("emailConfirmed").GetBoolean());
    }

    [Fact]
    public async Task Forgotten_password_can_be_replaced_once()
    {
        await Register();
        Assert.Equal(HttpStatusCode.NoContent,
            (await Post("account/forgot-password", new { email = "nobody@test.com" })).StatusCode);
        Assert.Single(await _store.Outbox());

        await Post("account/forgot-password", new { email = StoreFixture.Email });
        var reset = new { email = StoreFixture.Email, code = await LinkParameter("code"), newPassword = "N3w-Pa$$word" };

        Assert.Equal(HttpStatusCode.NoContent, (await Post("account/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("account/reset-password", reset)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await LogIn(Password));
        Assert.Equal(HttpStatusCode.OK, await LogIn(reset.newPassword));
    }

    [Fact]
    public async Task Built_in_password_reset_queues_an_email_for_every_request()
    {
        await Register();
        await Post("account/confirm-email",
            new { userId = await LinkParameter("userId"), code = await LinkParameter("code") });

        await Post("forgotPassword", new { email = StoreFixture.Email });
        await Post("forgotPassword", new { email = StoreFixture.Email });

        Assert.Equal(2, (await _store.Outbox()).Count(x => x.Subject == "Reset your password"));
    }

    [Fact]
    public async Task Logged_in_customer_never_sees_the_account_that_took_over_their_old_email()
    {
        await Register();
        await LogIn(Password); // This login keeps the old address until it is renewed

        await using (var db = _store.Db())
        {
            await db.Users.ExecuteUpdateAsync(x => x.SetProperty(u => u.Email, "new@test.com")
                .SetProperty(u => u.UserName, "new@test.com").SetProperty(u => u.NormalizedUserName, "NEW@TEST.COM"));
        }

        await Register();

        var info = await _client.GetFromJsonAsync<JsonElement>("/api/account/user-info");
        Assert.Equal("new@test.com", info.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Only_buyers_can_review_and_a_second_review_replaces_the_first()
    {
        await Register();
        const string url = "/api/products/1/reviews";
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _client.PutAsJsonAsync(url, new { rating = 5, comment = "x" })).StatusCode);

        await LogIn(Password);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PutAsJsonAsync(url, new { rating = 5, comment = "x" })).StatusCode);

        await _store.PutCart(StoreFixture.Item(1, 1));
        await _store.StartCheckout();
        await _store.PlaceOrder();
        await _store.SendWebhook("payment_intent.succeeded");

        Assert.Equal(HttpStatusCode.BadRequest,
            (await _client.PutAsJsonAsync(url, new { rating = 6, comment = "x" })).StatusCode);
        await _client.PutAsJsonAsync(url, new { rating = 5, comment = "Great" });
        await _client.PutAsJsonAsync(url, new { rating = 2, comment = "They broke" });

        var result = await _client.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal((2.0, 1, true), (result.GetProperty("averageRating").GetDouble(),
            result.GetProperty("count").GetInt32(), result.GetProperty("canReview").GetBoolean()));

        var review = result.GetProperty("reviews")[0];
        Assert.Equal("<i>Anna</i> B.", review.GetProperty("authorName").GetString());
        Assert.Equal(HttpStatusCode.NoContent,
            (await _client.DeleteAsync($"{url}/{review.GetProperty("id").GetInt32()}")).StatusCode);
    }

    [Fact]
    public async Task Wishlist_keeps_a_product_once()
    {
        await Register();
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/api/wishlist")).StatusCode);
        await LogIn(Password);

        await _client.PutAsync("/api/wishlist/1", null);
        await _client.PutAsync("/api/wishlist/1", null);
        await _client.PutAsync("/api/wishlist/2", null);
        await _client.DeleteAsync("/api/wishlist/2");
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PutAsync("/api/wishlist/99", null)).StatusCode);

        var products = await _client.GetFromJsonAsync<JsonElement>("/api/wishlist");
        Assert.Equal("Boots", Assert.Single(products.EnumerateArray()).GetProperty("name").GetString());
    }
}
