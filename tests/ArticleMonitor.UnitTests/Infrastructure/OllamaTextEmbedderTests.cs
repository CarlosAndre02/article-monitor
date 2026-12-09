using System.Text.Json;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Infrastructure.Embeddings;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Time.Testing;
using OllamaSharp.Models.Exceptions;
using DomainEmbedding = ArticleMonitor.Domain.Scoring.Embedding;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class OllamaTextEmbedderTests
{
    private static readonly EmbeddingOptions Options =
        new() { Model = "embeddinggemma", Timeout = TimeSpan.FromMinutes(1) };

    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_model_label_names_the_provider_the_model_and_the_size() =>
        Assert.Equal("ollama/embeddinggemma@256", Embedder(Answering(768)).Model);

    [Fact]
    public async Task Each_article_gets_its_embedding_in_order_cut_to_the_stored_size()
    {
        var generator = Answering(768);

        var embeddings = await Embedder(generator).EmbedArticlesAsync(
            [new("IPCA sobe", "Alta dos preços"), new("Copom decide", null)], Ct);

        Assert.Equal(2, embeddings.Count);
        Assert.All(embeddings, embedding => Assert.Equal(DomainEmbedding.Dimensions, embedding.Values.Length));
        Assert.Equal(
            ["title: IPCA sobe | text: Alta dos preços", "title: Copom decide | text: Copom decide"],
            generator.Requests.Single());
        Assert.True(embeddings[0].Similarity(embeddings[1]) < 1, "Each text has its own embedding.");
    }

    [Fact]
    public async Task A_query_is_embedded_with_the_retrieval_prompt()
    {
        var generator = Answering(768);

        await Embedder(generator).EmbedQueryAsync("Selic. taxa Selic, Copom", Ct);

        Assert.Equal(["task: search result | query: Selic. taxa Selic, Copom"], generator.Requests.Single());
    }

    [Fact]
    public async Task No_articles_never_calls_the_model()
    {
        var generator = Answering(768);

        Assert.Empty(await Embedder(generator).EmbedArticlesAsync([], Ct));
        Assert.Empty(generator.Requests);
    }

    [Fact]
    public async Task Fewer_embeddings_than_texts_is_an_invalid_answer()
    {
        var generator = new FakeGenerator((_, _) => Task.FromResult(Embeddings(Vector(768))));

        var failure = await Assert.ThrowsAsync<EmbeddingException>(
            () => Embedder(generator).EmbedArticlesAsync([new("A", null), new("B", null)], Ct));

        Assert.Equal(EmbeddingFailure.InvalidResponse, failure.Reason);
    }

    [Theory]
    [InlineData(DomainEmbedding.Dimensions - 1, 1f)]
    [InlineData(768, float.NaN)]
    [InlineData(768, 0f)]
    public async Task A_vector_too_short_or_without_a_valid_direction_is_an_invalid_answer(int length, float value)
    {
        var generator = new FakeGenerator((_, _) =>
            Task.FromResult(Embeddings(Enumerable.Repeat(value, length).ToArray())));

        var failure = await Assert.ThrowsAsync<EmbeddingException>(
            () => Embedder(generator).EmbedQueryAsync("Selic", Ct));

        Assert.Equal(EmbeddingFailure.InvalidResponse, failure.Reason);
    }

    [Fact]
    public async Task A_json_error_from_the_client_is_an_invalid_answer() =>
        Assert.Equal(EmbeddingFailure.InvalidResponse, await FailureOf(new JsonException("Bad token")));

    [Fact]
    public async Task An_unreachable_server_is_unavailable() =>
        Assert.Equal(EmbeddingFailure.Unavailable, await FailureOf(new HttpRequestException("Connection refused")));

    [Fact]
    public async Task A_model_the_server_refuses_is_unavailable() =>
        Assert.Equal(EmbeddingFailure.Unavailable, await FailureOf(new OllamaException("model not found")));

    [Fact]
    public async Task A_timeout_of_the_http_client_is_a_timeout() =>
        Assert.Equal(EmbeddingFailure.Timeout, await FailureOf(new TaskCanceledException("The request timed out.")));

    [Fact]
    public async Task No_answer_within_the_timeout_is_a_timeout()
    {
        var generator = new FakeGenerator(async (texts, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Embeddings(Vector(768));
        });

        var embedding = Embedder(generator).EmbedQueryAsync("Selic", Ct);
        _clock.Advance(Options.Timeout);
        var failure = await Assert.ThrowsAsync<EmbeddingException>(() => embedding);

        Assert.Equal(EmbeddingFailure.Timeout, failure.Reason);
    }

    [Fact]
    public async Task Stopping_the_caller_is_not_a_failure()
    {
        using var stop = new CancellationTokenSource();
        var generator = new FakeGenerator(async (texts, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Embeddings(Vector(768));
        });

        var embedding = Embedder(generator).EmbedQueryAsync("Selic", stop.Token);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => embedding);
    }

    private async Task<EmbeddingFailure> FailureOf(Exception exception)
    {
        var generator = new FakeGenerator((_, _) => throw exception);
        return (await Assert.ThrowsAsync<EmbeddingException>(
            () => Embedder(generator).EmbedQueryAsync("Selic", Ct))).Reason;
    }

    private OllamaTextEmbedder Embedder(FakeGenerator generator) =>
        new(generator, Microsoft.Extensions.Options.Options.Create(Options), _clock);

    /// <summary>A distinct valid vector for each text.</summary>
    private static FakeGenerator Answering(int length) =>
        new((texts, _) => Task.FromResult(Embeddings([.. texts.Select((_, index) => Vector(length, index))])));

    private static float[] Vector(int length, int axis = 0)
    {
        var values = Enumerable.Repeat(0.01f, length).ToArray();
        values[axis] = 1f;
        return values;
    }

    private static GeneratedEmbeddings<Embedding<float>> Embeddings(params float[][] vectors) =>
        [.. vectors.Select(vector => new Embedding<float>(vector))];

    private sealed class FakeGenerator(
        Func<IReadOnlyList<string>, CancellationToken, Task<GeneratedEmbeddings<Embedding<float>>>> answer)
        : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<IReadOnlyList<string>> Requests { get; } = [];

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var texts = values.ToList();
            Requests.Add(texts);
            return answer(texts, cancellationToken);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
