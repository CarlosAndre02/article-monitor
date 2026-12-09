using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Infrastructure.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

/// <summary>
/// Runs with the real analyzer, so the articles are plain Portuguese text. Unless a test says otherwise, every article
/// is a full semantic match (similarity at the high mark), and the lexical score weighs 0.6.
/// </summary>
public sealed class RelevanceScoringTests : IDisposable
{
    private const string Portuguese = "pt-BR";

    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan RetentionWindow = TimeSpan.FromDays(60);

    private static readonly TermCandidate[] InflationCloud =
    [
        new("IPCA", TermKind.Synonym, 0.9m),
        new("Copom", TermKind.Related, 0.6m),
        new("juros", TermKind.Related, 0.5m),
        new("economia", TermKind.Generic, 0.1m),
        new("inflação cósmica", TermKind.Negative, null),
    ];

    private readonly FakeTimeProvider _clock = new(Now);
    private static readonly RelevanceOptions Relevance =
        new() { LexicalWeight = 0.6, SimilarityLow = 0.12, SimilarityHigh = 0.40 };

    private readonly InMemoryScoreRepository _repository = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly LuceneTextAnalyzer _lucene = new();
    private readonly CountingAnalyzer _analyzer;
    private readonly RecordingLogger<RelevanceScoring> _logger = new();

    public RelevanceScoringTests() => _analyzer = new CountingAnalyzer(_lucene);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scores_the_articles_and_explains_where_each_term_appeared()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe em novembro", "Alta dos juros pressiona preços", "O IPCA acumulado e o Copom.");

        await RunAsync();

        var score = Assert.Single(_repository.Scores);
        Assert.Equal((1L, inflation.Id), (score.ArticleId, score.KeywordId));
        Assert.Equal(
            [new TermMatch("IPCA", 1, 0, 1), new TermMatch("juros", 0, 1, 0), new TermMatch("Copom", 0, 0, 1)],
            score.Matches);
        Assert.Equal((0.89m, 1m, 0.93m), (score.Lexical, score.Semantic, score.Relevance));
        Assert.Equal(1, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task The_similarity_raises_an_article_about_the_topic_and_lowers_one_that_only_mentions_it()
    {
        Ready("Inflação", InflationCloud);
        AddArticle(1, "Copom se reúne hoje", similarity: 0.40);
        AddArticle(2, "Copom se reúne hoje", similarity: 0.12);

        await RunAsync();

        var scores = _repository.Scores.OrderBy(score => score.ArticleId).ToList();
        Assert.Equal((0.48m, 1m, 0.69m), (scores[0].Lexical, scores[0].Semantic, scores[0].Relevance));
        Assert.Equal((0.48m, 0m, 0.29m), (scores[1].Lexical, scores[1].Semantic, scores[1].Relevance));
    }

    [Fact]
    public async Task A_keyword_without_its_embedding_waits_for_it_before_scoring()
    {
        var inflation = Ready("Inflação", InflationCloud, embedded: false);
        AddArticle(1, "IPCA sobe em novembro");

        Assert.Equal(0, await RunAsync());
        Assert.Empty(_repository.Scores);
        Assert.Equal(0, inflation.ScoredThroughArticleId);

        inflation.CompleteEmbedding(Vectors.Keyword, FakeTextEmbedder.FakeModel);
        await RunAsync();

        Assert.Equal((1L, 1L), (Assert.Single(_repository.Scores).ArticleId, inflation.ScoredThroughArticleId));
    }

    [Fact]
    public async Task A_keyword_embedded_by_another_model_waits_for_an_embedding_of_the_current_one()
    {
        var inflation = Ready("Inflação", InflationCloud, embedded: false);
        inflation.CompleteEmbedding(Vectors.Keyword, "ollama/another-model@256");
        AddArticle(1, "IPCA sobe em novembro");

        Assert.Equal(0, await RunAsync());
        Assert.Empty(_repository.Scores);
    }

    [Fact]
    public async Task An_article_not_embedded_yet_stops_the_batch_so_no_article_is_skipped()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        AddArticle(2, "IPCA cai", similarity: null);
        AddArticle(3, "IPCA estável");

        await RunAsync();

        Assert.Equal([1L], _repository.Scores.Select(score => score.ArticleId));
        Assert.Equal(1, inflation.ScoredThroughArticleId);

        var waiting = _repository.Articles.Single(article => article.Id == 2);
        _repository.Articles[_repository.Articles.IndexOf(waiting)] =
            waiting with { Embedding = Vectors.WithSimilarity(0.40) };
        await RunAsync();

        Assert.Equal([1L, 2L, 3L], _repository.Scores.Select(score => score.ArticleId).Order());
        Assert.Equal(3, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task A_keyword_without_its_cloud_is_never_scored_until_the_cloud_exists()
    {
        var pending = _repository.Add(Keyword.Register(KeywordText.From("Inflação"), null, Now));
        var failed = _repository.Add(Failed("Selic"));
        AddArticle(1, "IPCA sobe em novembro");

        Assert.Equal(0, await RunAsync());
        Assert.Empty(_repository.Scores);
        Assert.Equal((0L, 0L), (pending.ScoredThroughArticleId, failed.ScoredThroughArticleId));

        Complete(pending, InflationCloud);
        pending.CompleteEmbedding(Vectors.Keyword, FakeTextEmbedder.FakeModel);
        await RunAsync();

        Assert.Equal(pending.Id, Assert.Single(_repository.Scores).KeywordId);
    }

    [Fact]
    public async Task Lead_only_articles_and_articles_without_lead_score_by_the_fields_they_have()
    {
        Ready("Inflação", InflationCloud);
        AddArticle(1, "Copom se reúne hoje", lead: "IPCA de novembro sai amanhã", content: null);
        AddArticle(2, "Copom se reúne hoje", lead: null, content: "O IPCA de novembro sai amanhã.");

        await RunAsync();

        var scores = _repository.Scores.OrderBy(score => score.ArticleId).ToList();
        Assert.Equal(
            [new TermMatch("Copom", 1, 0, 0), new TermMatch("IPCA", 0, 1, 0)],
            scores[0].Matches.OrderBy(match => match.Term));
        Assert.Equal(
            [new TermMatch("Copom", 1, 0, 0), new TermMatch("IPCA", 0, 0, 1)],
            scores[1].Matches.OrderBy(match => match.Term));
        Assert.True(scores[0].Lexical > scores[1].Lexical, "The lead weighs more than the body.");
    }

    [Fact]
    public async Task A_new_keyword_scores_the_articles_already_stored_within_the_retention_window()
    {
        AddArticle(1, "IPCA de setembro", collectedAt: Now - RetentionWindow - TimeSpan.FromDays(1));
        AddArticle(2, "IPCA de novembro", collectedAt: Now - TimeSpan.FromDays(10));
        var inflation = Ready("Inflação", InflationCloud);

        await RunAsync();

        Assert.Equal(2L, Assert.Single(_repository.Scores).ArticleId);
        Assert.Equal(2, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task Each_article_is_analyzed_once_whatever_the_number_of_keywords()
    {
        Ready("Inflação", InflationCloud);
        Ready("Selic", [new("Copom", TermKind.Related, 0.6m)]);
        Ready("Câmbio", [new("dólar", TermKind.Synonym, 0.9m)]);
        AddArticle(1, "Copom eleva a Selic", content: "O dólar cai.");
        AddArticle(2, "IPCA sobe", content: "Juros e dólar.");

        await RunAsync();

        Assert.Equal(1, _analyzer.Analyzed.Count(text => text == "Copom eleva a Selic"));
        Assert.Equal(1, _analyzer.Analyzed.Count(text => text == "IPCA sobe"));
        Assert.Contains(_logger.Entries, entry => entry.Message.StartsWith(
            "Scored 2 articles for 3 keywords: 6 pairs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_keyword_catches_up_without_scoring_again_for_the_ones_up_to_date()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe", content: "Copom e juros.");
        AddArticle(2, "Copom decide juros");
        await RunAsync();
        var selic = Ready("Selic", [new("Copom", TermKind.Related, 0.6m)]);

        await RunAsync();

        Assert.Equal(2, _repository.Scores.Count(score => score.KeywordId == inflation.Id));
        Assert.Equal(2, _repository.Scores.Count(score => score.KeywordId == selic.Id));
        Assert.Equal((2L, 2L), (inflation.ScoredThroughArticleId, selic.ScoredThroughArticleId));
    }

    [Fact]
    public async Task An_article_collected_moments_ago_stops_the_batch_so_no_earlier_id_is_skipped()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        AddArticle(2, "IPCA cai", collectedAt: Now - TimeSpan.FromSeconds(30));
        AddArticle(3, "IPCA estável");

        await RunAsync();

        Assert.Equal([1L], _repository.Scores.Select(score => score.ArticleId));
        Assert.Equal(1, inflation.ScoredThroughArticleId);

        _clock.Advance(ArticleSettling.Delay);
        await RunAsync();

        Assert.Equal([1L, 2L, 3L], _repository.Scores.Select(score => score.ArticleId).Order());
    }

    [Fact]
    public async Task A_keyword_scored_by_another_version_of_the_rule_is_scored_again_from_the_start()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        await RunAsync();
        _repository.ScoredWithVersion(inflation, 7);

        await RunAsync();

        Assert.Equal(1L, Assert.Single(_repository.Scores).ArticleId);
        Assert.Equal((1L, Rule().Version), (inflation.ScoredThroughArticleId, inflation.ScoringVersion));
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("scores of rule version 7 deleted"));
    }

    [Fact]
    public async Task New_relevance_settings_score_every_keyword_again_with_them()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        await RunAsync();
        var before = Assert.Single(_repository.Scores).Relevance;

        await RunAsync(new RelevanceOptions { LexicalWeight = 1, SimilarityLow = 0.12, SimilarityHigh = 0.40 });

        var after = Assert.Single(_repository.Scores);
        Assert.NotEqual(before, after.Relevance);
        Assert.Equal(after.Lexical, after.Relevance);
        Assert.Equal(1, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task Noise_and_excluded_articles_are_not_stored_but_count_as_scored()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "Time vence o clássico", content: "Leia também: economia cresce.");
        AddArticle(2, "Inflação cósmica explica o universo", lead: "O IPCA não tem nada a ver.");

        await RunAsync();

        Assert.Empty(_repository.Scores);
        Assert.Equal(2, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task A_batch_that_could_not_be_saved_is_scored_again_by_the_next_run()
    {
        var inflation = Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        _repository.OnSave = () => SaveKeywordResult.Stale;

        await RunAsync();

        Assert.Empty(_repository.Scores);
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("the batch is scored again"));

        _repository.OnSave = () => SaveKeywordResult.Saved;
        await RunAsync();

        Assert.Single(_repository.Scores);
        Assert.Equal(1, inflation.ScoredThroughArticleId);
    }

    [Fact]
    public async Task Each_run_with_work_logs_its_counts_and_time()
    {
        Ready("Inflação", InflationCloud);
        AddArticle(1, "IPCA sobe");
        AddArticle(2, "Time vence o clássico");

        Assert.Equal(2, await RunAsync());

        var entry = Assert.Single(
            _logger.Entries, entry => entry.Message.StartsWith("Scored", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.StartsWith("Scored 2 articles for 1 keywords: 2 pairs, 1 scores stored, in ", entry.Message);
    }

    [Fact]
    public async Task A_run_without_work_logs_nothing()
    {
        Ready("Inflação", InflationCloud);

        Assert.Equal(0, await RunAsync());
        Assert.Empty(_logger.Entries);
    }

    public void Dispose() => _lucene.Dispose();

    private Task<int> RunAsync(RelevanceOptions? relevance = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IScoreRepository>(_repository)
            .BuildServiceProvider();
        var options = Options.Create(new CollectionOptions { RetentionWindow = RetentionWindow });

        return new RelevanceScoring(
                services.GetRequiredService<IServiceScopeFactory>(),
                _analyzer,
                Rule(relevance),
                options,
                _clock,
                _logger)
            .RunAsync(Ct);
    }

    private ScoringRule Rule(RelevanceOptions? relevance = null) =>
        new(Options.Create(relevance ?? Relevance), _embedder);

    private Keyword Ready(string text, IReadOnlyList<TermCandidate> cloud, bool embedded = true)
    {
        var keyword = _repository.Add(Keyword.Register(KeywordText.From(text), null, Now));
        Complete(keyword, cloud);
        if (embedded) keyword.CompleteEmbedding(Vectors.Keyword, FakeTextEmbedder.FakeModel);
        return keyword;
    }

    // As the term cloud generation does, and saves.
    private void Complete(Keyword keyword, IReadOnlyList<TermCandidate> candidates)
    {
        Assert.True(keyword.TryBeginAttempt(Now));
        Assert.True(TermCloud.TryCreate(keyword.ToText(), candidates, out var cloud));
        keyword.CompleteGeneration(cloud, "fake/model", Now);
        _repository.ScoredWithVersion(keyword, keyword.ScoringVersion);
    }

    private static Keyword Failed(string text)
    {
        var keyword = Keyword.Register(KeywordText.From(text), null, Now);
        while (keyword.Status == KeywordStatus.Pending)
        {
            keyword.TryBeginAttempt(Now);
            keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now);
        }

        return keyword;
    }

    private void AddArticle(
        long id,
        string title,
        string? lead = null,
        string? content = null,
        DateTimeOffset? collectedAt = null,
        double? similarity = 0.40) =>
        _repository.Articles.Add(new ArticleToScore(
            id,
            title,
            lead,
            content,
            Portuguese,
            collectedAt ?? Now - TimeSpan.FromMinutes(10),
            similarity is { } value ? Vectors.WithSimilarity(value) : null));
}
