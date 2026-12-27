using API.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace API.Tests;

/// <summary>Starts the real program, with all services registered as they are in production.</summary>
public sealed class StartupTests : IDisposable
{
    // Development is stricter: it also finds services that would share one database connection between all requests
    public static WebApplicationFactory<AccountController> NewShop(Action<IWebHostBuilder>? configure = null) =>
        new WebApplicationFactory<AccountController>().WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development")
                .UseSetting("Database:MigrateOnStart", "false")
                // Nothing listens there
                .UseSetting("ConnectionStrings:DefaultConnection",
                    "Server=127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=1")
                .UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=200")
                .UseSetting("ConnectionStrings:RedisVector", "127.0.0.1:1,connectTimeout=200")
                .UseSetting("Email:SmtpHost", "");
            configure?.Invoke(host);
        });

    private readonly WebApplicationFactory<AccountController> _app = NewShop();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Shop_starts_while_the_database_and_redis_are_down()
    {
        using var client = _app.CreateClient();

        Assert.Equal("Healthy", await client.GetStringAsync("/health/live"));
    }

    // The AI search has a Redis of its own, which is down as well
    [Fact]
    public void Product_pages_do_not_need_the_ai_search()
    {
        using var scope = _app.Services.CreateScope();

        Assert.NotNull(ActivatorUtilities.CreateInstance<ProductsController>(scope.ServiceProvider));
    }
}
