using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Infrastructure.Embeddings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.LiveTests;

/// <summary>
/// The embedder against the local Ollama, with the worker's default model (<c>ollama pull embeddinggemma</c>).
/// Catches what the fake generator cannot: a model that answers in another size, or prompts that lose the meaning.
/// </summary>
public sealed class EmbeddingLiveTests
{
    private const string Query = "Selic: Taxa básica de juros do Banco Central. taxa Selic, juros, Copom";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public async Task An_article_with_no_lead_and_a_keyword_with_no_description_are_embedded()
    {
        await using var services = CreateServices();
        var embedder = services.GetRequiredService<ITextEmbedder>();

        var articles = await embedder.EmbedArticlesAsync([new("Copom mantém a Selic em 15% ao ano", null)], Ct);
        var keyword = await embedder.EmbedQueryAsync("Selic. taxa Selic, juros, Copom", Ct);

        Assert.All([Assert.Single(articles), keyword], AssertUnitLength);
    }

    [Fact(Explicit = true)]
    public async Task An_article_on_the_keyword_is_closer_than_an_unrelated_one()
    {
        await using var services = CreateServices();
        var embedder = services.GetRequiredService<ITextEmbedder>();

        var articles = await embedder.EmbedArticlesAsync(
            [
                new("Ata do Copom indica juros altos por mais tempo", "Banco Central vê inflação acima da meta"),
                new("Flamengo vence o Palmeiras no Maracanã", "Gol no fim do segundo tempo decide o clássico"),
            ],
            Ct);
        var keyword = await embedder.EmbedQueryAsync(Query, Ct);

        var (related, unrelated) = (keyword.Similarity(articles[0]), keyword.Similarity(articles[1]));
        Assert.True(related > unrelated, $"Related {related:F3}, unrelated {unrelated:F3}.");
    }

    private static void AssertUnitLength(Embedding embedding)
    {
        Assert.Equal(Embedding.Dimensions, embedding.Values.Length);
        Assert.Equal(1, embedding.Similarity(embedding), tolerance: 1e-5);
    }

    private static ServiceProvider CreateServices() =>
        new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddEnvironmentVariables().Build())
            .AddEmbeddings()
            .BuildServiceProvider();
}
