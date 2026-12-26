using API.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace API.Tests;

/// <summary>Starts the real program, with all services registered as they are in production.</summary>
public sealed class StartupTests : IDisposable
{
    // Development is stricter: it also finds services that would share one database connection between all requests
    private readonly WebApplicationFactory<AccountController> _app = new WebApplicationFactory<AccountController>()
        .WithWebHostBuilder(host => host
            .UseEnvironment("Development")
            .UseSetting("Database:MigrateOnStart", "false")
            // Nothing listens there
            .UseSetting("ConnectionStrings:DefaultConnection",
                "Server=127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=1")
            .UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=200")
            .UseSetting("ConnectionStrings:RedisVector", "127.0.0.1:1,connectTimeout=200")
            .UseSetting("Email:SmtpHost", ""));

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Shop_starts_while_the_database_and_redis_are_down()
    {
        using var client = _app.CreateClient();

        Assert.Equal("Healthy", await client.GetStringAsync("/health/live"));
    }
}
