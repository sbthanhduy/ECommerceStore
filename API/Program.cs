using System.ClientModel;
using API.Extensions;
using API.Middleware;
using API.RequestHelpers;
using API.SignalR;
using Core.Entities;
using Core.Interfaces;
using Infrastructure;
using Infrastructure.Data;
using Infrastructure.Helpers;
using Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.SemanticKernel;
using OpenAI;
using OpenAI.Embeddings;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StackExchange.Redis;
using Stripe;
using CouponService = Infrastructure.Services.CouponService;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resourse => resourse.AddService(builder.Environment.ApplicationName))
    .WithTracing(tracing => tracing.AddHttpClientInstrumentation().AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddHttpClientInstrumentation().AddAspNetCoreInstrumentation().AddRuntimeInstrumentation())
    .UseOtlpExporter();

builder.Logging.AddOpenTelemetry(options =>
{
    options.IncludeScopes = true;
    options.IncludeFormattedMessage = true;
});

OpenAiSettings openAiSettings = builder.Configuration.GetRequiredSection("OpenAi").Get<OpenAiSettings>();
IKernelBuilder kernelBuilder = builder.Services.AddKernel();
kernelBuilder.AddOpenAIChatCompletion(openAiSettings.ChatCompletionModelId, new Uri(openAiSettings.Endpoint), openAiSettings.ChatCompletionApiKey);
builder.Services.AddSingleton(_ => new EmbeddingClient(openAiSettings.TextEmbeddingModelId,
    new ApiKeyCredential(openAiSettings.TextEmbeddingApiKey),
    new OpenAIClientOptions { Endpoint = new Uri(openAiSettings.Endpoint) }).AsIEmbeddingGenerator());
builder.Services.AddRedisJsonCollection<ProductVector>("products",
    _ => ConnectRedis("RedisVector").GetDatabase());
builder.Services.AddScoped<IProductSearchIndex, ProductSearchIndex>();
builder.Services.AddHostedService<SearchIndexBackfillService>();

builder.Services.AddDbContext<StoreContext>(opt =>
{
    opt.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.EnableRetryOnFailure());
});
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped(typeof(IGenericRepository<>), typeof(GenericRepository<>));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddCors();
builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectRedis("Redis"));
builder.Services.AddSingleton<ICartService, CartService>();
builder.Services.AddSingleton<IResponseCacheService, ResponseCacheService>();

builder.Services.Configure<CloudinarySettings>(builder.Configuration.GetSection("CloudinarySettings"));

builder.Services.AddAuthorization();
builder.Services.AddIdentityApiEndpoints<AppUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<StoreContext>();

// These keys protect login cookies and email links. Kept in the database, so a new deployment
// doesn't log everyone out and several servers can work side by side.
builder.Services.AddDataProtection().SetApplicationName("skinet").PersistKeysToDbContext<StoreContext>();

builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<StoreEmails>();
builder.Services.AddSingleton<IEmailTransport, SmtpEmailTransport>();
builder.Services.AddScoped<EmailOutboxProcessor>();
builder.Services.AddHostedService<EmailOutboxService>();
builder.Services.AddSingleton<IEmailSender<AppUser>, IdentityEmailSender>();
builder.Services.AddScoped<IOrderFulfilmentService, OrderFulfilmentService>();
builder.Services.AddScoped<IStockService, StockService>();
builder.Services.AddScoped<ISaleLimitService, SaleLimitService>();
builder.Services.AddHostedService<ExpiredOrdersService>();
builder.Services.AddOptions<CheckoutSettings>().Bind(builder.Configuration.GetSection("Checkout"))
    .Validate(x => x.ReservationMinutes is >= 5 and <= 120, "Checkout:ReservationMinutes must be 5 to 120")
    .ValidateOnStart();

builder.Services.AddOptions<TaxSettings>().Bind(builder.Configuration.GetSection("Tax"))
    .Validate(x => x.IsValid(), "The Tax settings need a default country, and rates and a time zone for every country")
    .ValidateOnStart();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ITaxService, TaxService>();

builder.Services.AddHealthChecks()
    .AddDbContextCheck<StoreContext>()
    .AddCheck<RedisHealthCheck>("redis");

var stripeKey = builder.Configuration["StripeSettings:SecretKey"];
builder.Services.AddSingleton<IStripeClient>(
    new StripeClient(string.IsNullOrWhiteSpace(stripeKey) ? null : stripeKey));
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ICouponService, CouponService>();
builder.Services.AddScoped<IPhotoService, PhotoService>();
builder.Services.AddHostedService<UnusedMediaService>();
builder.Services.AddStoreNotifications(builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Cannot get redis connection string"));
builder.Services.AddClientFileCompression();
builder.Services.AddStoreRateLimits();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseMiddleware<ExceptionMiddleware>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:4200", "https://localhost:4200"];

app.UseCors(x => x.AllowAnyHeader().AllowAnyMethod().AllowCredentials()
    .WithOrigins(allowedOrigins));

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.UseClientFiles();

app.MapControllers();
app.MapGroup("api").MapIdentityApi<AppUser>() // api/login
    .RequireRateLimiting(RateLimitPolicies.Sensitive);
app.MapHub<NotificationHub>("/hub/notifications");
// live: the process runs. ready: it can also reach the database and Redis.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready");
app.MapFallbackToController("Index", "Fallback");

// Several servers must not update the database at the same time. There, one "dotnet API.dll --migrate" runs before
// the servers start, and they have Database:MigrateOnStart switched off.
var migrateOnly = args.Contains("--migrate");

try
{
    if (migrateOnly || app.Configuration.GetValue("Database:MigrateOnStart", true)) await MigrateAsync();
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex, "Database migration or seeding failed");
    throw;
}

if (migrateOnly) return;

app.Run();

// Also works while Redis is down, and connects once it is back
ConnectionMultiplexer ConnectRedis(string name)
{
    var configuration = ConfigurationOptions.Parse(builder.Configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"Cannot get the {name} connection string"), true);
    configuration.AbortOnConnectFail = false;
    return ConnectionMultiplexer.Connect(configuration);
}

async Task MigrateAsync()
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<StoreContext>();
    var userManager = services.GetRequiredService<UserManager<AppUser>>();
    await context.Database.MigrateAsync();
    await StoreContextSeed.SeedAsync(context, userManager, app.Configuration);
}
