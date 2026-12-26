using System.Security.Claims;
using System.Text.Encodings.Web;
using API.Extensions;
using API.RequestHelpers;
using API.SignalR;
using Core.Entities;
using Core.Interfaces;
using Core.Specifications;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StackExchange.Redis;
using Xunit;

namespace API.Tests;

/// <summary>Needs a real Redis: set TEST_REDIS to its address, like the GitHub build does.</summary>
public sealed class RedisFactAttribute : FactAttribute
{
    public static string? Redis => Environment.GetEnvironmentVariable("TEST_REDIS");

    public RedisFactAttribute()
    {
        if (string.IsNullOrEmpty(Redis)) Skip = "TEST_REDIS is not set";
    }
}

/// <summary>What has to work when several servers run the shop together.</summary>
public sealed class ScalingTests : IDisposable
{
    private readonly StoreFixture _store = new();

    public void Dispose() => _store.Dispose();

    private static async Task<WebApplication> StartServer()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, EmailHeaderAuth>("test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddStoreNotifications(RedisFactAttribute.Redis!);

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHub<NotificationHub>("/hub/notifications");
        await app.StartAsync();
        return app;
    }

    private static async Task<(HubConnection, TaskCompletionSource<string>)> Connect(WebApplication server, string email)
    {
        // The same options as the web client
        var connection = new HubConnectionBuilder().WithUrl(server.Urls.First() + "/hub/notifications", options =>
        {
            options.Headers["X-Email"] = email;
            options.Transports = HttpTransportType.WebSockets;
            options.SkipNegotiation = true;
        }).Build();

        var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<string>("OrderCompleteNotification", x => received.TrySetResult(x));
        await connection.StartAsync();
        return (connection, received);
    }

    [RedisFact]
    public async Task Notification_reaches_a_customer_on_another_server_and_nobody_else()
    {
        await using var first = await StartServer();
        await using var second = await StartServer();
        var (anna, annaReceived) = await Connect(first, "anna@test.com");
        var (ben, benReceived) = await Connect(first, "ben@test.com");
        await using var _ = anna;
        await using var __ = ben;

        // Stripe's message about the payment arrives at the other server
        var hub = second.Services.GetRequiredService<IHubContext<NotificationHub>>();
        await hub.Clients.Group(NotificationHub.GroupFor("Anna@test.com")).SendAsync("OrderCompleteNotification", "paid");

        Assert.Equal("paid", await annaReceived.Task.WaitAsync(TimeSpan.FromSeconds(10)));

        // Sent later, so when it is here the first one would have been too
        await hub.Clients.Group(NotificationHub.GroupFor("ben@test.com")).SendAsync("OrderCompleteNotification", "for ben");
        Assert.Equal("for ben", await benReceived.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [RedisFact]
    public async Task Only_one_server_at_a_time_fills_the_search_index()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(RedisFactAttribute.Redis!);
        await redis.GetDatabase().KeyDeleteAsync("lock:search-index");

        var busy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var index = Substitute.For<IProductSearchIndex>();
        index.GetMissingIdsAsync(default!, default).ReturnsForAnyArgs(async _ =>
        {
            Interlocked.Increment(ref started);
            await busy.Task;
            return (IReadOnlyList<int>)[];
        });

        var services = new ServiceCollection().AddScoped(_ => _store.Db()).AddSingleton(index).BuildServiceProvider();
        await using var _ = services;
        SearchIndexBackfillService NewServer() => new(services.GetRequiredService<IServiceScopeFactory>(), redis,
            NullLogger<SearchIndexBackfillService>.Instance);
        using var first = NewServer();
        using var second = NewServer();

        await first.StartAsync(default);
        await second.StartAsync(default);
        await Task.Delay(500);
        Assert.Equal(1, started);

        busy.SetResult();
        await Task.WhenAny(first.ExecuteTask!, second.ExecuteTask!).WaitAsync(TimeSpan.FromSeconds(5));

        // Free again for a server that waits or starts later
        Assert.False(await redis.GetDatabase().KeyExistsAsync("lock:search-index"));

        await first.StopAsync(default);
        await second.StopAsync(default);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Saved_copy_of_a_personal_page_is_only_for_visitors(bool loggedIn, int cacheReads)
    {
        var cache = Substitute.For<IResponseCacheService>();
        cache.GetCachedResponseAsync(default!).ReturnsForAnyArgs("\"saved\"");
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(cache).BuildServiceProvider(),
            User = new ClaimsPrincipal(loggedIn ? new ClaimsIdentity("test") : new ClaimsIdentity())
        };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var context = new ActionExecutingContext(action, [], new Dictionary<string, object?>(), new object());
        var ran = false;

        await new CacheAttribute(30) { AnonymousOnly = true }.OnActionExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult(new ActionExecutedContext(action, [], new object()) { Result = new OkObjectResult("own") });
        });

        Assert.Equal(loggedIn, ran);
        await cache.Received(cacheReads).GetCachedResponseAsync(Arg.Any<string>());
        await cache.DidNotReceiveWithAnyArgs().CacheResponseAsync(default!, default!, default);
    }

    [Theory]
    [InlineData("index.html", "no-cache")]
    [InlineData("main-ABCD1234.js", "public, max-age=31536000, immutable")]
    [InlineData("coat-zara1.png", "public, max-age=86400")]
    [InlineData("favicon.ico", "public, max-age=86400")]
    public void Only_files_with_a_hash_in_their_name_are_kept_forever(string file, string expected) =>
        Assert.Equal(expected, ClientFilesExtensions.CacheControlFor(file));

    [Theory]
    [InlineData("priceAsc")]
    [InlineData("priceDesc")]
    [InlineData("name")]
    public void Products_with_the_same_price_or_name_appear_on_one_page_only(string sort)
    {
        // In memory, because SQLite can't sort by price. The database may return equal products in any order.
        var products = new[] { 5, 2, 9, 1, 7, 3, 8, 6, 4 }.Select(id => new Product
        {
            Id = id, Name = "Same", Description = "d", Price = 7m, PictureUrl = "p", PicturePublicId = "",
            Type = "same", Brand = "same"
        }).AsQueryable();

        var ids = Enumerable.Range(1, 3).SelectMany(page => SpecificationEvaluator<Product>.GetQuery(products,
            new ProductSpecification(new ProductSpecParams { Sort = sort, PageIndex = page, PageSize = 3 })))
            .Select(x => x.Id).ToList();

        Assert.Equal(sort == "priceDesc" ? Enumerable.Range(1, 9).Reverse() : Enumerable.Range(1, 9), ids);
    }

    [Fact]
    public async Task A_long_email_queue_is_worked_off_without_waiting()
    {
        var transport = Substitute.For<IEmailTransport>();
        transport.IsConfigured.Returns(true);

        await using (var db = _store.Db())
        {
            db.OutboxEmails.AddRange(Enumerable.Range(1, 45).Select(x => new OutboxEmail
            {
                To = $"{x}@test.com", Subject = "s", HtmlBody = "b"
            }));
            await db.SaveChangesAsync();
        }

        await using var services = new ServiceCollection().AddLogging().AddSingleton(transport)
            .AddScoped(_ => _store.Db()).AddScoped<EmailOutboxProcessor>().BuildServiceProvider();
        using var service = new EmailOutboxService(services.GetRequiredService<IServiceScopeFactory>(), transport,
            NullLogger<EmailOutboxService>.Instance);

        await service.StartAsync(default);
        // Well before the next round after 10 seconds
        for (var i = 0; i < 50 && transport.ReceivedCalls().Count(x => x.GetMethodInfo().Name == "SendAsync") < 45; i++)
            await Task.Delay(100);
        await service.StopAsync(default);

        await transport.Received(45).SendAsync(Arg.Any<OutboxEmail>(), Arg.Any<CancellationToken>());
        Assert.All(await _store.Outbox(), x => Assert.NotNull(x.SentAt));
    }

    private sealed class EmailHeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Email, Request.Headers["X-Email"].ToString())], "test");
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), "test")));
        }
    }
}
