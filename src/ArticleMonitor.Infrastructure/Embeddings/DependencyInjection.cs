using ArticleMonitor.Application.Embeddings;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace ArticleMonitor.Infrastructure.Embeddings;

public static class EmbeddingDependencyInjection
{
    private const string OllamaHttpClientName = "ollama-embeddings";

    /// <summary>The model behind <see cref="ITextEmbedder"/>. Needs the <c>Embedding</c> configuration.</summary>
    public static IServiceCollection AddEmbeddings(this IServiceCollection services)
    {
        services.AddOptions<EmbeddingOptions>()
            .BindConfiguration(EmbeddingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // The embedder's own timeout governs, so the HTTP client never cuts a request first.
        services.AddHttpClient(OllamaHttpClientName, (provider, client) =>
        {
            client.BaseAddress = provider.GetRequiredService<IOptions<EmbeddingOptions>>().Value.OllamaEndpoint;
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITextEmbedder>(provider => new OllamaTextEmbedder(
            CreateGenerator(provider),
            provider.GetRequiredService<IOptions<EmbeddingOptions>>(),
            provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    private static OllamaApiClient CreateGenerator(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<EmbeddingOptions>>().Value;
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(OllamaHttpClientName);
        return new OllamaApiClient(http, options.Model);
    }
}
