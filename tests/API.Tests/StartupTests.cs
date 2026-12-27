using API.Controllers;
using Core.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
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
                .UseSetting("Email:SmtpHost", "")
                .UseSetting("CloudinarySettings:CloudName", "");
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
    public void Product_pages_do_not_need_the_ai_search_or_the_picture_storage()
    {
        using var scope = _app.Services.CreateScope();

        Assert.NotNull(ActivatorUtilities.CreateInstance<ProductsController>(scope.ServiceProvider));
    }

    [Fact]
    public async Task Pictures_are_refused_without_the_picture_storage()
    {
        using var scope = _app.Services.CreateScope();
        var photos = scope.ServiceProvider.GetRequiredService<IPhotoService>();
        using var picture = new MemoryStream([1, 2, 3]);

        Assert.NotNull((await photos.AddPhotoAsync(new FormFile(picture, 0, 3, "Picture", "boots.png"))).Error);
        Assert.NotNull((await photos.DeletePhotoAsync("boots")).Error);
    }
}
