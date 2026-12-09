using System.Text.Json;
using ArticleMonitor.Application.Embeddings;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp.Models.Exceptions;
using DomainEmbedding = ArticleMonitor.Domain.Scoring.Embedding;

namespace ArticleMonitor.Infrastructure.Embeddings;

/// <summary>
/// Embeds texts with the model served by Ollama. The model's vector is cut to the first
/// <see cref="DomainEmbedding.Dimensions"/> values, which EmbeddingGemma is trained to keep meaningful (Matryoshka).
/// Every failure becomes an <see cref="EmbeddingException"/>, which the caller handles by waiting.
/// </summary>
internal sealed class OllamaTextEmbedder(
    IEmbeddingGenerator<string, Embedding<float>> generator,
    IOptions<EmbeddingOptions> options,
    TimeProvider clock) : ITextEmbedder
{
    public string Model => options.Value.ModelLabel;

    public async Task<IReadOnlyList<DomainEmbedding>> EmbedArticlesAsync(
        IReadOnlyList<ArticleText> articles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(articles);
        if (articles.Count == 0) return [];

        return await EmbedAsync([.. articles.Select(EmbeddingPrompt.ForArticle)], cancellationToken);
    }

    public async Task<DomainEmbedding> EmbedQueryAsync(string query, CancellationToken cancellationToken) =>
        (await EmbedAsync([EmbeddingPrompt.ForQuery(query)], cancellationToken))[0];

    private async Task<IReadOnlyList<DomainEmbedding>> EmbedAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(options.Value.Timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        GeneratedEmbeddings<Embedding<float>> generated;
        try
        {
            generated = await generator.GenerateAsync(texts, options: null, linked.Token);
        }
        // Also a timeout of the HTTP client itself, which does not cancel the token passed in.
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new EmbeddingException(EmbeddingFailure.Timeout, "The model did not answer in time.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or OllamaException)
        {
            throw new EmbeddingException(EmbeddingFailure.Unavailable, exception.Message, exception);
        }
        catch (JsonException exception)
        {
            throw new EmbeddingException(EmbeddingFailure.InvalidResponse, "The answer is not valid JSON.", exception);
        }

        if (generated.Count != texts.Count)
        {
            throw new EmbeddingException(
                EmbeddingFailure.InvalidResponse, $"{generated.Count} embeddings for {texts.Count} texts.");
        }

        return [.. generated.Select(ToEmbedding)];
    }

    private static DomainEmbedding ToEmbedding(Embedding<float> generated)
    {
        var vector = generated.Vector.Span;
        if (vector.Length >= DomainEmbedding.Dimensions
            && DomainEmbedding.TryCreate(vector[..DomainEmbedding.Dimensions], out var embedding))
        {
            return embedding;
        }

        throw new EmbeddingException(
            EmbeddingFailure.InvalidResponse,
            $"An embedding of {vector.Length} values, not at least {DomainEmbedding.Dimensions} finite ones.");
    }
}
