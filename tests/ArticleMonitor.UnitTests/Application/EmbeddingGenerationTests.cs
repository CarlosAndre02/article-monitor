using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

public class EmbeddingGenerationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(60);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly InMemoryEmbeddingRepository _repository = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly RecordingLogger<EmbeddingGeneration> _logger = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_article_with_a_title_and_no_lead_is_embedded_from_its_title()
    {
        AddArticle(1, "IPCA sobe em novembro", lead: null);

        Assert.Equal(EmbeddingRunResult.Completed, await RunAsync());

        Assert.Equal(new ArticleText("IPCA sobe em novembro", null), Assert.Single(_embedder.ArticleBatches.Single()));
        var stored = _repository.Embeddings[1];
        Assert.Equal(FakeTextEmbedder.FakeModel, stored.Model);
    }

    [Fact]
    public async Task A_keyword_without_description_is_embedded_from_its_text_and_terms()
    {
        var selic = Ready("Selic", description: null);

        Assert.Equal(EmbeddingRunResult.Completed, await RunAsync());

        Assert.Equal("Selic. taxa Selic, Copom", Assert.Single(_embedder.Queries));
        Assert.Equal((Vectors.Keyword, FakeTextEmbedder.FakeModel), (selic.Embedding, selic.EmbeddingModel));
    }

    [Fact]
    public async Task A_keyword_with_description_is_embedded_with_it()
    {
        Ready("Selic", "Taxa básica de juros");

        await RunAsync();

        Assert.Equal("Selic: Taxa básica de juros. taxa Selic, Copom", Assert.Single(_embedder.Queries));
    }

    [Fact]
    public async Task Only_ready_keywords_without_an_embedding_of_the_current_model_are_embedded()
    {
        _repository.Add(Keyword.Register(KeywordText.From("Pendente"), null, Now));
        var current = Ready("Atual", description: null);
        current.CompleteEmbedding(Vectors.Keyword, FakeTextEmbedder.FakeModel);
        var older = Ready("Antiga", description: null);
        older.CompleteEmbedding(Vectors.Keyword, "ollama/older@256");
        Commit(current, older);

        await RunAsync();

        Assert.Equal(["Antiga. taxa Selic, Copom"], _embedder.Queries);
        Assert.Equal(FakeTextEmbedder.FakeModel, older.EmbeddingModel);
    }

    [Fact]
    public async Task Articles_are_embedded_in_batches_in_id_order_within_the_retention_window()
    {
        AddArticle(1, "Antigo", collectedAt: Now - RetentionWindow - TimeSpan.FromDays(1));
        for (var id = 2; id <= EmbeddingGeneration.BatchSize + 6; id++) AddArticle(id, $"Artigo {id}");

        await RunAsync();

        Assert.Equal([EmbeddingGeneration.BatchSize, 5], _embedder.ArticleBatches.Select(batch => batch.Count));
        Assert.Equal(
            Enumerable.Range(2, EmbeddingGeneration.BatchSize + 5).Select(id => (long)id),
            _repository.Embeddings.Keys.Order());
    }

    [Fact]
    public async Task An_article_collected_moments_ago_waits_so_no_earlier_id_is_skipped()
    {
        AddArticle(1, "Assentado");
        AddArticle(2, "Recente", collectedAt: Now - TimeSpan.FromSeconds(30));
        AddArticle(3, "Assentado também");

        await RunAsync();
        Assert.Equal([1L], _repository.Embeddings.Keys);

        _clock.Advance(ArticleSettling.Delay);
        await RunAsync();
        Assert.Equal([1L, 2L, 3L], _repository.Embeddings.Keys.Order());
    }

    [Fact]
    public async Task Each_batch_and_each_keyword_logs_how_long_the_model_took()
    {
        Ready("Selic", description: null);
        AddArticle(1, "IPCA sobe");
        AddArticle(2, "Copom decide");

        await RunAsync();

        var keyword = Assert.Single(
            _logger.Entries, entry => entry.Message.StartsWith("Embedded keyword", StringComparison.Ordinal));
        var articles = Assert.Single(
            _logger.Entries, entry => entry.Message.StartsWith("Embedded 2 articles", StringComparison.Ordinal));
        Assert.Equal((LogLevel.Information, LogLevel.Information), (keyword.Level, articles.Level));
        Assert.Matches(@"^Embedded keyword 1 with fake/embedder@256 in \d{2}:\d{2}:\d{2}", keyword.Message);
        Assert.Matches(@"^Embedded 2 articles with fake/embedder@256 in \d{2}:\d{2}:\d{2}", articles.Message);
    }

    [Fact]
    public async Task A_run_without_work_logs_nothing()
    {
        Assert.Equal(EmbeddingRunResult.Completed, await RunAsync());
        Assert.Empty(_logger.Entries);
    }

    [Theory]
    [InlineData(EmbeddingFailure.Unavailable)]
    [InlineData(EmbeddingFailure.Timeout)]
    [InlineData(EmbeddingFailure.InvalidResponse)]
    public async Task A_failing_model_stores_nothing_and_the_next_run_starts_over(EmbeddingFailure reason)
    {
        var selic = Ready("Selic", description: null);
        AddArticle(1, "IPCA sobe");
        _embedder.Failure = reason;

        Assert.Equal(EmbeddingRunResult.Failed, await RunAsync());

        Assert.Null(selic.Embedding);
        Assert.Empty(_repository.Embeddings);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains($"failed ({reason})", entry.Message, StringComparison.Ordinal);

        _embedder.Failure = null;
        Assert.Equal(EmbeddingRunResult.Completed, await RunAsync());

        Assert.NotNull(selic.Embedding);
        Assert.Equal([1L], _repository.Embeddings.Keys);
    }

    [Fact]
    public async Task A_model_failing_on_the_articles_keeps_the_keywords_already_embedded()
    {
        var selic = Ready("Selic", description: null);
        AddArticle(1, "IPCA sobe");
        _embedder.ArticleFailure = EmbeddingFailure.Timeout;

        Assert.Equal(EmbeddingRunResult.Failed, await RunAsync());

        Assert.NotNull(selic.Embedding);
        Assert.Empty(_repository.Embeddings);
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Warning
            && entry.Message.StartsWith("Embedding 1 articles failed (Timeout)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_save_that_lost_a_race_is_discarded_and_done_again_by_the_next_run()
    {
        var selic = Ready("Selic", description: null);
        AddArticle(1, "IPCA sobe");
        _repository.OnSave = () => SaveKeywordResult.Stale;

        Assert.Equal(EmbeddingRunResult.Completed, await RunAsync());

        Assert.Empty(_repository.Embeddings);
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("embedding is discarded"));
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("the batch is embedded again"));

        _repository.OnSave = () => SaveKeywordResult.Saved;
        await RunAsync();

        Assert.Equal(FakeTextEmbedder.FakeModel, selic.EmbeddingModel);
        Assert.Equal([1L], _repository.Embeddings.Keys);
    }

    private Task<EmbeddingRunResult> RunAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<IEmbeddingRepository>(_repository)
            .BuildServiceProvider();
        var options = Options.Create(new CollectionOptions { RetentionWindow = RetentionWindow });

        return new EmbeddingGeneration(
            services.GetRequiredService<IServiceScopeFactory>(), _embedder, options, _clock, _logger).RunAsync(Ct);
    }

    private Keyword Ready(string text, string? description)
    {
        var keyword = Keyword.Register(KeywordText.From(text), KeywordDescription.From(description), Now);
        Assert.True(keyword.TryBeginAttempt(Now));
        Assert.True(TermCloud.TryCreate(
            keyword.ToText(), [new("taxa Selic", TermKind.Synonym, 1m), new("Copom", TermKind.Related, 0.6m)],
            out var cloud));
        keyword.CompleteGeneration(cloud, "anthropic/claude-haiku-5-5", Now);
        return _repository.Add(keyword);
    }

    // As if saved: a keyword read again keeps what was set on it.
    private void Commit(params Keyword[] keywords)
    {
        foreach (var keyword in keywords)
            _ = _repository.TrySaveKeywordAsync(keyword, Ct);
    }

    private void AddArticle(long id, string title, string? lead = "Lead", DateTimeOffset? collectedAt = null) =>
        _repository.Articles.Add(new ArticleToEmbed(id, title, lead, collectedAt ?? Now - TimeSpan.FromMinutes(10)));
}
