using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using API.Controllers;
using API.DTOs;
using API.SignalR;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Core.Interfaces;
using Infrastructure.Data;
using Infrastructure.Helpers;
using Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Stripe;
using Xunit;
using Product = Core.Entities.Product;

namespace API.Tests;

/// <summary>Real controllers, services and database (SQLite). Only Redis and Stripe's servers are faked.</summary>
public sealed class StoreFixture : IDisposable
{
    private const string WebhookSecret = "whsec_test";
    public const string CartId = "cart";
    public const string Email = "buyer@test.com";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public FakeStripe Stripe { get; } = new();
    public FakeCarts Carts { get; } = new();

    public StoreFixture()
    {
        _connection.Open();
        using var db = Db();
        db.Database.EnsureCreated();
        db.DeliveryMethods.Add(new DeliveryMethod
        {
            Id = 1, ShortName = "UPS", DeliveryTime = "1 day", Description = "Fast", Price = 5.99m
        });
        db.Products.Add(NewProduct(1, "Boots", 19.99m, 10));
        db.Products.Add(NewProduct(2, "Watch", 1000m, 3));
        db.SaveChanges();
    }

    public StoreContext Db() => new(new DbContextOptionsBuilder<StoreContext>().UseSqlite(_connection).Options);

    private static Product NewProduct(int id, string name, decimal price, int stock) => new()
    {
        Id = id, Name = name, Description = name, Price = price, PictureUrl = "p", PicturePublicId = "",
        Type = "t", Brand = "b", QuantityInStock = stock
    };

    public static CartItem Item(int productId, int quantity, decimal price = 0.01m) => new()
    {
        ProductId = productId, Quantity = quantity, Price = price,
        ProductName = "forged name", PictureUrl = "forged", Brand = "b", Type = "t"
    };

    public Task PutCart(params CartItem[] items) => new CartController(Carts, new UnitOfWork(Db())).UpdateCart(new ShoppingCart
    {
        Id = CartId, Items = [.. items], DeliveryMethodId = 1
    });

    /// <summary>Prices include tax in VN, and tax is added on top in SG.</summary>
    public static TaxService Taxes(TimeProvider? clock = null)
    {
        var settings = new TaxSettings
        {
            DefaultCountry = "VN",
            Countries = new Dictionary<string, CountryTaxSettings>
            {
                ["VN"] = new()
                {
                    TimeZone = "Asia/Ho_Chi_Minh",
                    Rates =
                    [
                        new TaxRateSettings { From = new DateOnly(2025, 7, 1), Percent = 8 },
                        new TaxRateSettings { From = new DateOnly(2027, 1, 1), Percent = 10 }
                    ]
                },
                ["SG"] = new()
                {
                    Name = "GST", PricesIncludeTax = false,
                    Rates = [new TaxRateSettings { From = new DateOnly(2024, 1, 1), Percent = 9 }]
                }
            }
        };
        Assert.True(settings.IsValid());

        return new TaxService(Options.Create(settings), clock ?? new FixedClock("2026-12-26T12:00:00Z"));
    }

    public static StoreEmails Emails { get; } =
        new(Options.Create(new EmailSettings { ClientUrl = "https://shop.test/" }));

    public OrderFulfilmentService Fulfilment(StoreContext db) => new(new UnitOfWork(db), Payments(db),
        new StockService(db), Emails, NullLogger<OrderFulfilmentService>.Instance);

    public async Task<List<OutboxEmail>> Outbox()
    {
        await using var db = Db();
        return await db.OutboxEmails.OrderBy(x => x.Id).ToListAsync();
    }

    private PaymentService Payments(StoreContext db)
    {
        var client = new StripeClient("sk_test_x", httpClient: Stripe);
        return new PaymentService(client, Carts, new Infrastructure.Services.CouponService(client), Taxes(),
            new SaleLimitService(db), new UnitOfWork(db));
    }

    /// <summary>The account with this email address, created when there is none yet.</summary>
    public string BuyerId(string email = Email)
    {
        using var db = Db();
        var user = db.Users.SingleOrDefault(x => x.Email == email);

        if (user == null)
        {
            user = new AppUser { UserName = email, Email = email };
            db.Users.Add(user);
            db.SaveChanges();
        }

        return user.Id;
    }

    public async Task StartCheckout()
    {
        await using var db = Db();
        await Payments(db).CreateOrUpdatePaymentIntent(CartId, BuyerId());
    }

    public async Task<ActionResult<OrderDto>> PlaceOrder(string email = Email, string country = "VN",
        bool sendCard = true)
    {
        await using var db = Db();
        var controller = new OrdersController(Carts, Payments(db), Fulfilment(db), new StockService(db),
            new SaleLimitService(db), new UnitOfWork(db), Options.Create(new CheckoutSettings()))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.Email, email), new Claim(ClaimTypes.NameIdentifier, BuyerId(email))], "test"))
                }
            }
        };

        return await controller.CreateOrder(new CreateOrderDto
        {
            CartId = CartId,
            DeliveryMethodId = 1,
            PaymentSummary = sendCard
                ? new PaymentSummary { Last4 = "0042", Brand = "visa", ExpMonth = 1, ExpYear = 2030 }
                : null,
            ShippingAddress = new ShippingAddress
            {
                Name = "n", Line1 = "l", City = "c", State = "s", PostalCode = "p", Country = country
            }
        });
    }

    public async Task<IActionResult> SendWebhook(string type, string? signature = null)
    {
        var status = type == "payment_intent.succeeded" ? "succeeded" : "requires_payment_method";
        var json = JsonSerializer.Serialize(new
        {
            id = "evt_1", @object = "event", api_version = StripeConfiguration.ApiVersion, type,
            request = (string?)null,
            data = new { @object = Stripe.Intent(status) }
        });

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var hash = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookSecret),
            Encoding.UTF8.GetBytes($"{timestamp}.{json}"))).ToLowerInvariant();

        var http = new DefaultHttpContext();
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        http.Request.Headers["Stripe-Signature"] = signature ?? $"t={timestamp},v1={hash}";

        await using var db = Db();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection([new("StripeSettings:WhSecret", WebhookSecret)]).Build();

        return await new PaymentsController(Payments(db), Carts, new UnitOfWork(db), Emails,
            new StockService(db), NullLogger<PaymentsController>.Instance, config,
            Substitute.For<IHubContext<NotificationHub>>())
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        }.StripeWebhook();
    }

    public async Task<int> Stock(int productId)
    {
        await using var db = Db();
        return (await db.Products.SingleAsync(x => x.Id == productId)).QuantityInStock;
    }

    public async Task<List<Order>> Orders()
    {
        await using var db = Db();
        return await db.Orders.Include(x => x.OrderItems).Include(x => x.DeliveryMethod).ToListAsync();
    }

    public void Dispose() => _connection.Dispose();
}

public sealed class FixedClock(string utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() =>
        DateTimeOffset.Parse(utcNow, CultureInfo.InvariantCulture);
}

public class FakeCarts : ICartService
{
    private readonly Dictionary<string, string> _carts = [];

    public Task<ShoppingCart?> GetCartAsync(string key) => Task.FromResult(
        _carts.TryGetValue(key, out var json) ? JsonSerializer.Deserialize<ShoppingCart>(json) : null);

    public Task<ShoppingCart?> SetCartAsync(ShoppingCart cart)
    {
        _carts[cart.Id] = JsonSerializer.Serialize(cart);
        return GetCartAsync(cart.Id);
    }

    public Task<bool> DeleteCartAsync(string key) => Task.FromResult(_carts.Remove(key));
}

/// <summary>Holds the latest payment intent the way Stripe would.</summary>
public class FakeStripe : IHttpClient
{
    private int _created;

    public long Amount { get; private set; }
    public string Status { get; set; } = "requires_payment_method";
    public object? Coupon { get; set; }
    public bool RefundsFail { get; set; }
    public bool ChargesFail { get; set; }

    /// <summary>Like Stripe, a repeated idempotency key is the same refund.</summary>
    public Dictionary<string, string?> Refunds { get; } = [];

    public object Intent(string? status = null) => new
    {
        id = $"pi_{_created}", @object = "payment_intent", amount = Amount, status = status ?? Status,
        client_secret = $"secret_{_created}", metadata = new { cart_id = StoreFixture.CartId }, latest_charge = "ch_1"
    };

    public async Task<StripeResponse> MakeRequestAsync(StripeRequest request, CancellationToken cancellationToken = default)
    {
        object body;

        if (request.Uri.AbsolutePath.StartsWith("/v1/promotion_codes", StringComparison.Ordinal))
        {
            object[] codes = Coupon == null
                ? []
                : [new { id = "promo_1", @object = "promotion_code", code = "SAVE", active = true, coupon = Coupon }];
            body = new { @object = "list", data = codes };
        }
        else if (request.Uri.AbsolutePath == "/v1/refunds")
        {
            var form = System.Web.HttpUtility.ParseQueryString(
                await request.Content!.ReadAsStringAsync(cancellationToken));

            if (!RefundsFail) Refunds[request.StripeHeaders["Idempotency-Key"]] = form["amount"];

            body = new { id = "re_1", @object = "refund", status = RefundsFail ? "failed" : "succeeded" };
        }
        else if (request.Uri.AbsolutePath == "/v1/charges/ch_1")
        {
            if (ChargesFail) throw new HttpRequestException("Stripe is down");

            body = new
            {
                id = "ch_1", @object = "charge",
                payment_method_details = new
                {
                    type = "card", card = new { brand = "mastercard", last4 = "0007", exp_month = 5, exp_year = 2031 }
                }
            };
        }
        else if (request.Uri.AbsolutePath.EndsWith("/cancel", StringComparison.Ordinal))
        {
            Status = "canceled";
            body = Intent();
        }
        else
        {
            if (request.Method == HttpMethod.Post)
            {
                var form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Amount = long.Parse(System.Web.HttpUtility.ParseQueryString(form)["amount"]!);

                if (request.Uri.AbsolutePath == "/v1/payment_intents")
                {
                    _created++;
                    Status = "requires_payment_method";
                }
            }

            body = Intent();
        }

        using var response = new HttpResponseMessage();
        return new StripeResponse(HttpStatusCode.OK, response.Headers, JsonSerializer.Serialize(body));
    }

    public Task<StripeStreamedResponse> MakeStreamingRequestAsync(StripeRequest request,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
