using System.Diagnostics;
using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Scoring;

public interface IRelevanceScoring
{
    /// <summary>
    /// Scores, batch by batch, every article not yet scored for a ready keyword, until all keywords are up to date.
    /// Returns how many articles were read.
    /// </summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Scores the articles for the ready keywords (ADRs 0010 and 0012). Each keyword keeps a cursor, the last article
/// scored for it: a new article is above every cursor, and a new or restarted keyword starts from 0, which is its
/// retroactive match. A batch starts at the lowest cursor, and each article in it is read and analyzed once for every
/// keyword still below it. Keywords and articles wait for their embeddings: the batch stops at the first article
/// without one.
/// </summary>
public sealed partial class RelevanceScoring(
    IServiceScopeFactory scopeFactory,
    ITextAnalyzer analyzer,
    ScoringRule rule,
    IOptions<CollectionOptions> collection,
    TimeProvider clock,
    ILogger<RelevanceScoring> logger) : IRelevanceScoring
{
    internal const int BatchSize = 200;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        await RestartOutdatedAsync(cancellationToken);

        var started = Stopwatch.GetTimestamp();
        var pass = new PassTally();
        while (await ScoreNextBatchAsync(pass, cancellationToken))
        {
        }

        if (pass.Articles > 0)
        {
            LogScored(
                logger, pass.Articles, pass.Keywords.Count, pass.Pairs, pass.Stored, Stopwatch.GetElapsedTime(started));
        }

        return pass.Articles;
    }

    /// <summary>
    /// Keywords scored by another version of the <see cref="ScoringRule"/> lose their scores and start over.
    /// </summary>
    private async Task RestartOutdatedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IScoreRepository>();

        var outdated = (await repository.ListReadyKeywordsAsync(cancellationToken))
            .Where(keyword => keyword.ScoringVersion != rule.Version)
            .ToList();
        foreach (var keyword in outdated)
        {
            var previous = keyword.ScoringVersion;
            keyword.RestartScoring(rule.Version);
            if (await repository.TryRestartAsync(keyword, cancellationToken) == SaveKeywordResult.Stale)
            {
                // The others were read with it; the next run reads them again.
                LogDiscarded(logger);
                return;
            }

            // A keyword that has just got its cloud has no scores yet: it only takes the version.
            if (previous != 0) LogRestarted(logger, keyword.Id, previous, rule.Version);
        }
    }

    private async Task<bool> ScoreNextBatchAsync(PassTally pass, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IScoreRepository>();

        // A keyword whose restart was not saved keeps its old version and waits for the next run; one without an
        // embedding of the rule's model waits for it.
        var keywords = (await repository.ListReadyKeywordsAsync(cancellationToken))
            .Where(keyword => keyword.ScoringVersion == rule.Version)
            .Where(keyword => keyword.Embedding is not null && keyword.EmbeddingModel == rule.EmbeddingModel)
            .ToList();
        if (keywords.Count == 0) return false;

        var now = clock.GetUtcNow();
        var articles = await repository.ListArticlesAsync(
            keywords.Min(keyword => keyword.ScoredThroughArticleId),
            now - collection.Value.RetentionWindow,
            BatchSize,
            rule.EmbeddingModel,
            cancellationToken);

        // Stops at the first article not settled yet (ArticleSettling) or not embedded yet: a cursor never passes an
        // article that was not scored.
        var ready = articles
            .TakeWhile(article => ArticleSettling.IsSettled(article.CollectedAt, now) && article.Embedding is not null)
            .ToList();
        if (ready.Count == 0) return false;

        var batch = Score(ready, keywords);
        if (await repository.TrySaveAsync(batch.Scores, cancellationToken) == SaveKeywordResult.Stale)
        {
            LogDiscarded(logger);
            return false;
        }

        pass.Add(ready.Count, batch);
        return true;
    }

    /// <summary>Scores each article for the keywords still below it, then moves their cursors past the batch.</summary>
    private ScoredBatch Score(IReadOnlyList<ArticleToScore> articles, IReadOnlyList<Keyword> keywords)
    {
        var clouds = new Dictionary<(int KeywordId, string Language), IReadOnlyList<ScoringTerm>>();
        var scores = new List<ArticleKeywordScore>();
        var scored = new HashSet<int>();
        var pairs = 0;

        foreach (var article in articles)
        {
            var due = keywords.Where(keyword => keyword.ScoredThroughArticleId < article.Id).ToList();
            if (due.Count == 0) continue;

            var text = analyzer.AnalyzeArticle(article.Title, article.Lead, article.Content, article.Language);
            foreach (var keyword in due)
            {
                var lexical = LexicalScorer.Score(text, CloudOf(keyword, article.Language));
                pairs++;
                scored.Add(keyword.Id);

                // Below the floor a pair is noise and not stored, so its similarity is not even computed.
                if (!lexical.IsStored) continue;

                var similarity = article.Embedding!.Similarity(keyword.Embedding!);
                var relevance = RelevanceScorer.Compose(lexical, similarity, rule.Weights);
                scores.Add(ArticleKeywordScore.Record(article.Id, keyword.Id, relevance));
            }
        }

        var last = articles[^1].Id;
        foreach (var keyword in keywords.Where(keyword => keyword.ScoredThroughArticleId < last))
            keyword.AdvanceScoring(last);

        return new ScoredBatch(scores, pairs, scored);

        IReadOnlyList<ScoringTerm> CloudOf(Keyword keyword, string language)
        {
            if (!clouds.TryGetValue((keyword.Id, language), out var cloud))
            {
                cloud = analyzer.AnalyzeCloud(keyword, language);
                clouds[(keyword.Id, language)] = cloud;
            }

            return cloud;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Scored {Articles} articles for {Keywords} keywords: {Pairs} pairs, {Stored} scores stored, "
            + "in {Elapsed}")]
    private static partial void LogScored(
        ILogger logger, int articles, int keywords, int pairs, int stored, TimeSpan elapsed);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Keyword {KeywordId}: scores of rule version {PreviousVersion} deleted; scoring again with "
            + "version {Version}")]
    private static partial void LogRestarted(ILogger logger, int keywordId, int previousVersion, int version);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "A keyword or an article changed or was removed during scoring; the batch is scored again")]
    private static partial void LogDiscarded(ILogger logger);

    private sealed record ScoredBatch(IReadOnlyList<ArticleKeywordScore> Scores, int Pairs, IReadOnlySet<int> Keywords);

    private sealed class PassTally
    {
        public int Articles { get; private set; }

        public int Pairs { get; private set; }

        public int Stored { get; private set; }

        public HashSet<int> Keywords { get; } = [];

        public void Add(int articles, ScoredBatch batch)
        {
            Articles += articles;
            Pairs += batch.Pairs;
            Stored += batch.Scores.Count;
            Keywords.UnionWith(batch.Keywords);
        }
    }
}
