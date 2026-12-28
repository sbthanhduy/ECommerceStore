using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CloudinaryDotNet.Actions;
using Core.Entities;
using Core.Entities.OrderAggregate;
using Infrastructure.Helpers;
using Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace API.Tests;

/// <summary>Pictures and videos: added one by one, saved with a product, and deleted when nothing uses them.</summary>
public sealed class ProductMediaTests : ProductApiTests
{
    private const string Cloudinary = "https://res.cloudinary.com/shop";
    private static readonly byte[] Rest = new byte[20];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, .. Rest];
    private static readonly byte[] Mp4 = [0, 0, 0, 0x20, .. "ftypisom"u8, .. Rest];
    private int _files;

    public ProductMediaTests()
    {
        Photos.AddPhotoAsync(Arg.Any<IFormFile>()).Returns(_ => new ImageUploadResult
        {
            PublicId = $"Ec-net8/p{++_files}", SecureUrl = new Uri($"{Cloudinary}/image/upload/v1/Ec-net8/p{_files}.png")
        });
        Photos.AddVideoAsync(Arg.Any<IFormFile>()).Returns(_ => new VideoUploadResult
        {
            PublicId = $"Ec-net8/v{++_files}", Duration = 11.6,
            SecureUrl = new Uri($"{Cloudinary}/video/upload/v1/Ec-net8/v{_files}.mov")
        });
        Photos.DeletePhotoAsync(Arg.Any<string>()).Returns(new DeletionResult());
        Photos.DeleteVideoAsync(Arg.Any<string>()).Returns(new DeletionResult());
    }

    private Task<HttpResponseMessage> Upload(byte[] content, string? role = "Admin") =>
        Send(HttpMethod.Post, "/api/products/media", role,
            new MultipartFormDataContent { { new ByteArrayContent(content), "file", "boots.jpg" } });

    private Task<HttpResponseMessage> AddYouTube(string url, string? role = "Admin") =>
        Send(HttpMethod.Post, "/api/products/media/youtube", role, JsonContent.Create(new { url }));

    private static async Task<JsonElement> Read(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<int> UploadId(byte[] content) => (await Read(await Upload(content))).GetProperty("id").GetInt32();

    private Task<HttpResponseMessage> SaveProduct(int? productId, params (int Id, string Caption, string Colour)[] media)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Boots"), "name" }, { new StringContent("d"), "description" },
            { new StringContent("t"), "type" }, { new StringContent("b"), "brand" },
            { new StringContent("12.50"), "price" }, { new StringContent("1"), "quantityInStock" },
            { new StringContent("Black"), "variants[0].colour" }, { new StringContent("12.50"), "variants[0].price" },
            { new StringContent("1"), "variants[0].quantityInStock" }
        };

        for (var i = 0; i < media.Length; i++)
        {
            form.Add(new StringContent($"{media[i].Id}"), $"media[{i}].id");
            form.Add(new StringContent(media[i].Caption), $"media[{i}].caption");
            form.Add(new StringContent(media[i].Colour), $"media[{i}].colour");
        }

        return productId == null
            ? Send(HttpMethod.Post, "/api/products", "Admin", form)
            : Send(HttpMethod.Put, $"/api/products/{productId}", "Admin", form);
    }

    private async Task<string[]> MediaOf(int productId) =>
        (await Client.GetFromJsonAsync<JsonElement>($"/api/products/{productId}")).GetProperty("media").EnumerateArray()
            .Select(x => $"{x.GetProperty("id")} {x.GetProperty("kind")} {x.GetProperty("caption")} {x.GetProperty("colour")}")
            .ToArray();

    private async Task<ProductMedia> Row(int id)
    {
        await using var db = Store.Db();
        return await db.ProductMedia.SingleAsync(x => x.Id == id);
    }

    [Fact]
    public async Task Only_admins_can_add_media()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(Jpeg, role: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Upload(Jpeg, "Customer")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AddYouTube("https://youtu.be/dQw4w9WgXcQ", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await AddYouTube("https://youtu.be/dQw4w9WgXcQ", "Customer")).StatusCode);
    }

    public static TheoryData<byte[], string?> Files => new()
    {
        { Jpeg, "Picture" },
        { [0x89, .. "PNG\r\n"u8, 0x1A, 0x0A, .. Rest], "Picture" },
        { [.. "RIFF"u8, 1, 2, 3, 4, .. "WEBPVP8 "u8], "Picture" },
        { Mp4, "Video" },
        { [0, 0, 0, 0x14, .. "ftypqt  "u8, .. Rest], "Video" },
        { [0, 0, 0, 0x18, .. "ftypheic"u8, .. Rest], null }, // a photo of an iPhone, not a video
        { [.. "RIFF"u8, 1, 2, 3, 4, .. "WAVEfmt "u8], null },
        { [.. "<html><script>alert(1)</script>"u8], null },
        { [0xFF, 0xD8, 0xFF], null }
    };

    // All of them are called boots.jpg
    [Theory]
    [MemberData(nameof(Files))]
    public async Task Files_are_recognised_by_their_content(byte[] content, string? kind)
    {
        var response = await Upload(content);

        if (kind == null) Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        else Assert.Equal(kind, (await Read(response)).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task Too_large_files_are_refused()
    {
        const int megabyte = 1024 * 1024;

        Assert.Equal(HttpStatusCode.BadRequest, (await Upload([.. Jpeg, .. new byte[10 * megabyte]])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Upload([.. Mp4, .. new byte[10 * megabyte]])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload([.. Mp4, .. new byte[40 * megabyte]])).StatusCode);
    }

    [Fact]
    public async Task Problems_of_the_file_storage_do_not_save_anything()
    {
        Photos.AddPhotoAsync(Arg.Any<IFormFile>())
            .Returns(new ImageUploadResult { Error = new Error { Message = "secret details" } });

        var response = await Upload(Jpeg);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain("secret", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await using var db = Store.Db();
        Assert.False(await db.ProductMedia.AnyAsync());
    }

    [Fact]
    public async Task New_product_shows_its_media_in_order_and_its_first_picture_in_lists()
    {
        var (video, first, second) = (await UploadId(Mp4), await UploadId(Jpeg), await UploadId(Jpeg));

        var response = await SaveProduct(null, (video, "Walking", ""), (second, " The sole ", "Black"), (first, "", "Red"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        // The product has no red variant, so this picture is for all colours
        Assert.Equal([$"{video} Video Walking ", $"{second} Picture The sole Black", $"{first} Picture  "], await MediaOf(id));

        var list = await Client.GetFromJsonAsync<JsonElement>("/api/products?sort=name");
        var product = list.GetProperty("data").EnumerateArray().Single(x => x.GetProperty("id").GetInt32() == id);
        Assert.Equal($"{Cloudinary}/image/upload/c_limit,h_600,w_600/f_auto/q_auto/v1/Ec-net8/p3.png",
            product.GetProperty("pictureUrl").GetString());
        Assert.False(product.TryGetProperty("media", out _));
        Assert.True(product.GetProperty("hasVideo").GetBoolean());
        Assert.Null((await Row(first)).DeleteAfter);

        await SaveProduct(id, (first, "", ""));
        await using var db = Store.Db();
        Assert.False((await db.Products.SingleAsync(x => x.Id == id)).HasVideo);
    }

    [Fact]
    public async Task Media_can_be_sorted_described_and_removed()
    {
        var (first, second, third) = (await UploadId(Jpeg), await UploadId(Jpeg), await UploadId(Jpeg));
        await SaveProduct(1, (first, "", ""), (second, "", ""));

        Assert.Equal(HttpStatusCode.NoContent,
            (await SaveProduct(1, (third, "New", ""), (first, "Side", ""))).StatusCode);

        Assert.Equal([$"{third} Picture New ", $"{first} Picture Side "], await MediaOf(1));
        await using var db = Store.Db();
        Assert.Contains("/p3.png", (await db.Products.SingleAsync(x => x.Id == 1)).PictureUrl, StringComparison.Ordinal);
        // Still there for a day, because pages can be cached
        var removed = await Row(second);
        Assert.Null(removed.ProductId);
        Assert.InRange(removed.DeleteAfter!.Value, DateTime.UtcNow.AddHours(23), DateTime.UtcNow.AddHours(25));
        await Photos.DidNotReceive().DeletePhotoAsync(Arg.Any<string>());
    }

    [Fact]
    public async Task Product_can_be_saved_without_mentioning_its_media()
    {
        var picture = await UploadId(Jpeg);
        await SaveProduct(1, (picture, "Side", ""));

        Assert.Equal(HttpStatusCode.NoContent, (await SaveProduct(1)).StatusCode);

        Assert.Equal([$"{picture} Picture Side "], await MediaOf(1));
    }

    [Fact]
    public async Task Product_needs_a_picture_that_is_not_used_elsewhere()
    {
        var (own, other, video, expired) =
            (await UploadId(Jpeg), await UploadId(Jpeg), await UploadId(Mp4), await UploadId(Jpeg));
        await SaveProduct(1, (own, "", ""));
        await SaveProduct(2, (other, "", ""));
        await using (var db = Store.Db())
        {
            await db.ProductMedia.Where(x => x.Id == expired)
                .ExecuteUpdateAsync(x => x.SetProperty(m => m.DeleteAfter, DateTime.UtcNow));
        }

        foreach (var wrong in new[] { other, video, expired, 999 })
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveProduct(1, (wrong, "", ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveProduct(null, (video, "", ""))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveProduct(null)).StatusCode);

        Assert.Equal([$"{own} Picture  "], await MediaOf(1));
        Assert.Equal([$"{other} Picture  "], await MediaOf(2));
    }

    [Fact]
    public async Task Deleting_a_product_releases_its_media()
    {
        var picture = await UploadId(Jpeg);
        await SaveProduct(1, (picture, "", ""));

        Assert.Equal(HttpStatusCode.NoContent, (await Send(HttpMethod.Delete, "/api/products/1", "Admin")).StatusCode);

        var row = await Row(picture);
        Assert.Null(row.ProductId);
        Assert.NotNull(row.DeleteAfter);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?app=desktop&v=dQw4w9WgXcQ&t=5s")]
    [InlineData(" youtu.be/dQw4w9WgXcQ?si=abc ")]
    [InlineData("https://m.youtube.com/shorts/dQw4w9WgXcQ")]
    [InlineData("https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ")]
    public async Task YouTube_links_become_the_player_without_cookies(string link)
    {
        var media = await Read(await AddYouTube(link));

        Assert.Equal(("YouTube", "https://www.youtube-nocookie.com/embed/dQw4w9WgXcQ",
                "https://i.ytimg.com/vi/dQw4w9WgXcQ/hqdefault.jpg"),
            (media.GetProperty("kind").GetString(), media.GetProperty("videoUrl").GetString(),
                media.GetProperty("pictureUrl").GetString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://vimeo.com/123456789")]
    [InlineData("https://www.youtube.com/@shop")]
    [InlineData("https://www.youtube.com/watch?v=tooshort")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQtoolong")]
    [InlineData("https://evil.test/?x=https://www.youtube.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://evil.test/youtu.be/dQw4w9WgXcQ")]
    [InlineData("javascript:alert(1)//youtu.be/dQw4w9WgXcQ")]
    public async Task Other_links_are_refused(string link) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await AddYouTube(link)).StatusCode);

    [Fact]
    public void Files_at_Cloudinary_are_asked_for_in_the_needed_size()
    {
        Assert.Equal($"{Cloudinary}/image/upload/c_limit,h_200,w_200/f_auto/q_auto/v1/a/b.png",
            CloudinaryUrls.Picture($"{Cloudinary}/image/upload/v1/a/b.png", 200));
        Assert.Equal($"{Cloudinary}/video/upload/{CloudinaryUrls.VideoVersion}/v1/a/b.mp4",
            CloudinaryUrls.Video($"{Cloudinary}/video/upload/v1/a/b.mov"));
        Assert.Equal($"{Cloudinary}/video/upload/c_limit,h_200,w_200/q_auto/v1/a/b.jpg",
            CloudinaryUrls.Still($"{Cloudinary}/video/upload/v1/a/b.mov", 200));
        Assert.Equal("/images/products/boots.png", CloudinaryUrls.Picture("/images/products/boots.png", 200));
    }

    [Fact]
    public async Task Files_that_nothing_uses_are_deleted_once_their_time_is_over()
    {
        var past = DateTime.UtcNow.AddMinutes(-1);
        ProductMedia New(string id, MediaKind kind = MediaKind.Picture, DateTime? deleteAfter = null) =>
            new() { Url = id, PublicId = id, Kind = kind, DeleteAfter = deleteAfter };

        await using (var db = Store.Db())
        {
            db.ProductMedia.AddRange(New("old", deleteAfter: past), New("video", MediaKind.Video, past),
                New("youtube", MediaKind.YouTube, past), New("fresh", deleteAfter: DateTime.UtcNow.AddHours(1)),
                New("sold", deleteAfter: past), New("broken", deleteAfter: past));
            (await db.Products.SingleAsync(x => x.Id == 1)).Media.Add(New("used"));
            db.OrderItems.Add(new OrderItem
            {
                ItemOrdered = new ProductItemOrdered { ProductName = "Boots", PictureUrl = CloudinaryUrls.Picture("https://x/sold.png", 600) }
            });
            await db.SaveChangesAsync();
        }

        Photos.DeletePhotoAsync("broken").Returns(new DeletionResult { Error = new Error { Message = "no" } });

        await using var services = new ServiceCollection()
            .AddScoped(_ => Store.Db()).AddSingleton(Photos).BuildServiceProvider();
        var service = new UnusedMediaService(services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<UnusedMediaService>.Instance);
        await service.ProcessAsync();
        await service.ProcessAsync(); // the second time there is nothing left to do

        await using (var db = Store.Db())
        {
            var left = await db.ProductMedia.ToDictionaryAsync(x => x.PublicId, x => x.DeleteAfter);
            Assert.Equal(["broken", "fresh", "sold", "used"], left.Keys.Order());
            Assert.Null(left["sold"]); // an order still shows it
            Assert.True(left["broken"] > DateTime.UtcNow.AddHours(23));
        }

        await Photos.Received(1).DeletePhotoAsync("old");
        await Photos.Received(1).DeleteVideoAsync("video");
        await Photos.Received(1).DeletePhotoAsync("broken");
        Assert.Equal(3, Photos.ReceivedCalls().Count());
    }

    [Fact]
    public async Task Similar_products_are_in_stock_and_the_closest_come_first()
    {
        await using (var db = Store.Db())
        {
            await db.Products.ExecuteDeleteAsync();
            foreach (var (id, type, brand, stock) in new[]
            {
                (10, "Boots", "A", 1), (11, "Hats", "A", 1), (12, "Boots", "B", 1), (13, "Boots", "A", 1),
                (14, "Boots", "A", 0), (15, "Hats", "B", 1), (16, "Boots", "C", 1), (17, "Boots", "D", 1)
            })
            {
                db.Products.Add(new Product
                {
                    Id = id, Name = "n", Description = "d", Price = 1, PictureUrl = "p", PicturePublicId = "",
                    Type = type, Brand = brand, QuantityInStock = stock
                });
            }
            await db.SaveChangesAsync();
        }

        async Task<string> Similar(int id) => string.Join(' ',
            (await Client.GetFromJsonAsync<JsonElement>($"/api/products/{id}/similar"))
            .EnumerateArray().Select(x => x.GetProperty("id")));

        Assert.Equal("13 17 16 12", await Similar(10));
        Assert.Equal("15 13 10", await Similar(11));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/products/99/similar")).StatusCode);
    }
}
