using ArticleMonitor.Application.Retention;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

public class ArticleRetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static readonly RelevanceOptions Relevance =
        new() { LexicalWeight = 0.5, SimilarityLow = 0.12, SimilarityHigh = 0.50 };

    private static readonly RetentionOptions Retention = new()
    {
        Window = TimeSpan.FromDays(14),
        RelevantGrace = TimeSpan.FromDays(7),
        MetadataGrace = TimeSpan.FromDays(7),
        MinRelevance = 0.6m,
    };

    private readonly InMemoryScoreRepository _scores = new();
    private readonly ScriptedRetentionRepository _retention = new();
    private readonly ScoringRule _rule = new(Options.Create(Relevance), new FakeTextEmbedder());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Expires_and_removes_by_the_policy_cutoffs()
    {
        await RunAsync();

        var criteria = Assert.Single(_retention.Expiries);
        Assert.Equal(
            new ExpiryCriteria(Now.AddDays(-14), Now.AddDays(-21), 0.6m, long.MaxValue),
            criteria);
        Assert.Equal([Now.AddDays(-28)], _retention.Deletions);
    }

    [Fact]
    public async Task Judges_only_the_articles_every_ready_keyword_has_scored()
    {
        Scored("Selic", through: 120);
        Scored("Dengue", through: 80);
        _scores.Add(Keyword.Register(KeywordText.From("Câmbio"), null, Now));

        await RunAsync();

        Assert.Equal(80, Assert.Single(_retention.Expiries).ThroughArticleId);
    }

    [Fact]
    public async Task A_keyword_scored_with_another_rule_holds_every_article_back()
    {
        Scored("Selic", through: 120);
        Scored("Dengue", through: 80, version: _rule.Version + 1);

        await RunAsync();

        Assert.Equal(0, Assert.Single(_retention.Expiries).ThroughArticleId);
    }

    [Fact]
    public async Task Runs_batch_after_batch_until_one_is_not_full()
    {
        foreach (var expired in new[] { ArticleRetention.BatchSize, ArticleRetention.BatchSize, 3 })
            _retention.Expired.Enqueue(expired);
        _retention.Deleted.Enqueue(ArticleRetention.BatchSize);

        var result = await RunAsync();

        Assert.Equal(new RetentionRunResult(2 * ArticleRetention.BatchSize + 3, ArticleRetention.BatchSize), result);
        Assert.Equal(3, _retention.Expiries.Count);
        Assert.Equal(2, _retention.Deletions.Count);
    }

    [Fact]
    public async Task Compacts_only_after_expiring_something()
    {
        await RunAsync();
        Assert.Equal(0, _retention.Compactions);

        _retention.Expired.Enqueue(1);
        await RunAsync();
        Assert.Equal(1, _retention.Compactions);
    }

    [Fact]
    public async Task Removing_alone_does_not_compact()
    {
        _retention.Deleted.Enqueue(5);

        await RunAsync();

        Assert.Equal(0, _retention.Compactions);
    }

    private Task<RetentionRunResult> RunAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<IScoreRepository>(_scores)
            .AddSingleton<IRetentionRepository>(_retention)
            .BuildServiceProvider();

        return new ArticleRetention(
                services.GetRequiredService<IServiceScopeFactory>(),
                _rule,
                Options.Create(Retention),
                new FakeTimeProvider(Now),
                new RecordingLogger<ArticleRetention>())
            .RunAsync(Ct);
    }

    // A ready keyword scored with the rule (or another version) up to an article.
    private void Scored(string text, long through, int? version = null)
    {
        var keyword = _scores.Add(Keyword.Register(KeywordText.From(text), null, Now));
        Assert.True(keyword.TryBeginAttempt(Now));
        Assert.True(TermCloud.TryCreate(keyword.ToText(), [new("termo", TermKind.Related, 0.5m)], out var cloud));
        keyword.CompleteGeneration(cloud, "fake/model", Now);
        keyword.RestartScoring(version ?? _rule.Version);
        keyword.AdvanceScoring(through);
        _scores.ScoredWithVersion(keyword, keyword.ScoringVersion);
    }

    /// <summary>Records each call; returns the queued counts, then 0.</summary>
    private sealed class ScriptedRetentionRepository : IRetentionRepository
    {
        public Queue<int> Expired { get; } = new();

        public Queue<int> Deleted { get; } = new();

        public List<ExpiryCriteria> Expiries { get; } = [];

        public List<DateTimeOffset> Deletions { get; } = [];

        public int Compactions { get; private set; }

        public Task<int> ExpireAsync(ExpiryCriteria criteria, int count, CancellationToken cancellationToken)
        {
            Expiries.Add(criteria);
            return Task.FromResult(Expired.TryDequeue(out var expired) ? expired : 0);
        }

        public Task<int> DeleteExpiredAsync(
            DateTimeOffset collectedBefore, int count, CancellationToken cancellationToken)
        {
            Deletions.Add(collectedBefore);
            return Task.FromResult(Deleted.TryDequeue(out var deleted) ? deleted : 0);
        }

        public Task CompactAsync(CancellationToken cancellationToken)
        {
            Compactions++;
            return Task.CompletedTask;
        }
    }
}
