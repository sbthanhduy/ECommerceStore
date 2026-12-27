using System.Security.Claims;
using System.Text.Encodings.Web;
using API.Controllers;
using API.Middleware;
using Core.Interfaces;
using Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace API.Tests;

/// <summary>Sends real HTTP requests, so authorization and form binding are covered too.</summary>
public abstract class ProductApiTests : IAsyncLifetime
{
    private WebApplication _app = null!;

    protected StoreFixture Store { get; } = new();
    protected IPhotoService Photos { get; } = Substitute.For<IPhotoService>();
    protected HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(ProductsController).Assembly);
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, RoleHeaderAuth>("test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddScoped(_ => Store.Db());
        builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
        builder.Services.AddSingleton(Photos);
        builder.Services.AddSingleton(Substitute.For<IProductSearchIndex>());
        builder.Services.AddSingleton(Substitute.For<IResponseCacheService>());

        _app = builder.Build();
        _app.UseMiddleware<ExceptionMiddleware>();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();
        await _app.StartAsync();
        Client = _app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        Store.Dispose();
    }

    protected Task<HttpResponseMessage> Send(HttpMethod method, string url, string? role, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (role != null) request.Headers.Add("X-Role", role);
        return Client.SendAsync(request);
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
