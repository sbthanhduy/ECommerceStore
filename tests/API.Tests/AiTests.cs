using System.Runtime.InteropServices;
using System.Text.Json;
using API.Controllers;
using CommunityToolkit.VectorData.Redis;
using Core.Entities;
using Core.Interfaces;
using Infrastructure.Data;
using Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using NSubstitute;
using StackExchange.Redis;
using Xunit;

namespace API.Tests;

/// <summary>Needs a real Redis with search: set TEST_REDIS_SEARCH to its address, like the GitHub build does.</summary>
public sealed class RedisSearchFactAttribute : FactAttribute
{
    public static string? Redis => Environment.GetEnvironmentVariable("TEST_REDIS_SEARCH");

    public RedisSearchFactAttribute()
    {
        if (string.IsNullOrEmpty(Redis)) Skip = "TEST_REDIS_SEARCH is not set";
    }
}

/// <summary>The AI packages change often. This shows whether they still understand the AI service and the search index.</summary>
public sealed class AiTests
{
    // Answers like OpenAI does, and repeats what it was asked
    private static async Task<WebApplication> StartAiService()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        app.MapPost("/v1/embeddings", (JsonElement request, HttpRequest http) =>
        {
            Assert.Equal("Bearer embedding-key", http.Headers.Authorization);
            float[] vector = [request.GetProperty("input")[0].GetString()!.Length, -1.5f];
            return new
            {
                @object = "list", model = "m", usage = new { prompt_tokens = 1, total_tokens = 1 },
                data = new[]
                {
                    new
                    {
                        @object = "embedding", index = 0,
                        embedding = Convert.ToBase64String(MemoryMarshal.AsBytes(vector.AsSpan()))
                    }
                }
            };
        });

        app.MapPost("/v1/chat/completions", (JsonElement request, HttpRequest http) =>
        {
            Assert.Equal("Bearer chat-key", http.Headers.Authorization);
            var question = request.GetProperty("messages").EnumerateArray().Last().GetProperty("content");
            var text = question.ValueKind == JsonValueKind.String ? question : question[0].GetProperty("text");
            return new
            {
                id = "1", @object = "chat.completion", created = 1, model = "m",
                usage = new { prompt_tokens = 1, completion_tokens = 1, total_tokens = 2 },
                choices = new[]
                {
                    new
                    {
                        index = 0, finish_reason = "stop",
                        message = new { role = "assistant", content = $"```json\n[\"{text.GetString()}\"]\n```" }
                    }
                }
            };
        });

        await app.StartAsync();
        return app;
    }

    [Fact]
    public async Task Understands_the_answers_of_the_ai_service()
    {
        await using var service = await StartAiService();
        await using var shop = StartupTests.NewShop(host => host
            .UseSetting("OpenAi:Endpoint", service.Urls.First() + "/v1")
            .UseSetting("OpenAi:TextEmbeddingApiKey", "embedding-key")
            .UseSetting("OpenAi:ChatCompletionApiKey", "chat-key"));
        using var scope = shop.Services.CreateScope();
        var services = scope.ServiceProvider;

        var vector = await services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>()
            .GenerateVectorAsync("boots");
        Assert.Equal([5f, -1.5f], vector.ToArray());

        using var store = new StoreFixture();
        var controller = new RagController(Substitute.For<IProductSearchIndex>(), services.GetRequiredService<Kernel>(),
            services.GetRequiredService<IChatCompletionService>(), new UnitOfWork(store.Db()));
        var summary = Assert.IsType<OkObjectResult>((await controller.GetAiSummary(1, default)).Result);
        Assert.Equal(["Boots"], Assert.IsAssignableFrom<IReadOnlyList<string>>(summary.Value));
    }

    [RedisSearchFact]
    public async Task Finds_products_that_an_earlier_version_of_the_shop_indexed()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(RedisSearchFactAttribute.Redis!);
        var db = redis.GetDatabase();
        var name = "test-" + Guid.NewGuid().ToString("N");

        // What Microsoft.SemanticKernel.Connectors.Redis 1.47 stored. Indexing again would cost money.
        await db.ExecuteAsync("FT.CREATE", name, "ON", "JSON", "PREFIX", "1", name + ":", "SCHEMA",
            "$.ProductId", "AS", "ProductId", "NUMERIC", "$.Name", "AS", "Name", "TAG",
            "$.Description", "AS", "Description", "TEXT", "$.Price", "AS", "Price", "NUMERIC",
            "$.Type", "AS", "Type", "TAG", "$.Brand", "AS", "Brand", "TAG",
            "$.DescriptionEmbedding", "AS", "DescriptionEmbedding", "VECTOR", "HNSW", "6",
            "TYPE", "FLOAT32", "DIM", "1536", "DISTANCE_METRIC", "COSINE");
        await db.ExecuteAsync("JSON.SET", name + ":1", "$", JsonSerializer.Serialize(new
        {
            ProductId = 1, Name = "Boots", Description = "warm boots for snow", Price = 19.99, Type = "t", Brand = "b",
            DescriptionEmbedding = WordEmbeddings.Vector("warm boots for snow")
        }));

        var index = new ProductSearchIndex(new WordEmbeddings(), new RedisJsonCollection<string, ProductVector>(db, name));
        Assert.Equal([2], await index.GetMissingIdsAsync([1, 2]));

        await index.IndexAsync(new Product
        {
            Id = 2, Name = "Hat", Description = "a red hat against the sun", Price = 5m, PictureUrl = "p",
            PicturePublicId = "", Type = "t", Brand = "b"
        });
        Assert.Empty(await index.GetMissingIdsAsync([1, 2]));
        Assert.Equal([1, 2], await index.SearchAsync("boots for snow"));
        Assert.Equal([2, 1], await index.SearchAsync("red hat"));

        await index.RemoveAsync(1);
        Assert.Equal([2], await index.SearchAsync("boots for snow"));
    }

    // Texts are close to each other when they share words
    private sealed class WordEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
    {
        public static float[] Vector(string text)
        {
            var vector = new float[1536];
            foreach (var word in text.Split(' ')) vector[word.Sum(x => x) % vector.Length]++;
            return vector;
        }

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(values.Select(x => new Embedding<float>(Vector(x)))));

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
