using System.ClientModel;
using Infrastructure.Helpers;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Embeddings;
using OpenAI;
using OpenAI.Chat;
using OpenAI.Embeddings;

#pragma warning disable SKEXP0001

namespace Infrastructure.Services;

public class TextEmbeddingGenerationService(): ITextEmbeddingGenerationService
{

    private readonly EmbeddingClient _client;
    public TextEmbeddingGenerationService(IOptions<OpenAiSettings> apiOptions) : this()
    {
        
        var options = new OpenAIClientOptions()
        {
            Endpoint = new Uri(apiOptions.Value.Endpoint),
        };

        _client = new EmbeddingClient(apiOptions.Value.TextEmbeddingModelId,
            new ApiKeyCredential(apiOptions.Value.TextEmbeddingApiKey), options);
    }
    public async Task<IList<ReadOnlyMemory<float>>> GenerateEmbeddingsAsync(IList<string> data, Kernel? kernel = null,
        CancellationToken cancellationToken = new CancellationToken())
    {
        OpenAIEmbeddingCollection response = await _client.GenerateEmbeddingsAsync(data, cancellationToken: cancellationToken);
        return response.Select(embedding => embedding.ToFloats()).ToList();
    }

    public IReadOnlyDictionary<string, object?> Attributes { get; }
}
