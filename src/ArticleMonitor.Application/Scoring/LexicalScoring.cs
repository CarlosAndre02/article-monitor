using System.Diagnostics;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Scoring;

public interface ILexicalScoring
{
    /// <summary>
    /// Scores, batch by batch, every article not yet scored for a ready keyword, until all keywords are up to date.
    /// Returns how many articles were read.
    /// </summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Scores the articles for the ready keywords (ADR 0010). Each keyword keeps a cursor, the last article scored for
/// it: a new article is above every cursor, and a new or restarted keyword starts from 0, which is its retroactive
/// match. A batch starts at the lowest cursor, and each article in it is read and analyzed once for every keyword
/// still below it.
/// </summary>
public sealed partial class LexicalScoring(
    IServiceScopeFactory scopeFactory,
    ITextAnalyzer analyzer,
    IOptions<CollectionOptions> collection,
    TimeProvider clock,
    ILogger<LexicalScoring> logger) : ILexicalScoring
{
    internal const int BatchSize = 200;

    /// <summary>Far longer than storing one article takes.</summary>
    internal static readonly TimeSpan SettleDelay = TimeSpan.FromMinutes(1);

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
    /// Keywords scored by an older <see cref="LexicalScorer.Version"/> lose their scores and start over.
    /// </summary>
    private async Task RestartOutdatedAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ILexicalScoreRepository>();

        var outdated = (await repository.ListReadyKeywordsAsync(cancellationToken))
            .Where(keyword => keyword.ScoringVersion != LexicalScorer.Version)
            .ToList();
        foreach (var keyword in outdated)
        {
            var previous = keyword.ScoringVersion;
            keyword.RestartScoring(LexicalScorer.Version);
            if (await repository.TryRestartAsync(keyword, cancellationToken) == SaveKeywordResult.Stale)
            {
                // The others were read with it; the next run reads them again.
                LogDiscarded(logger);
                return;
            }

            LogRestarted(logger, keyword.Id, previous, LexicalScorer.Version);
        }
    }

    private async Task<bool> ScoreNextBatchAsync(PassTally pass, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<ILexicalScoreRepository>();

        // A keyword whose restart was not saved keeps its old version and waits for the next run.
        var keywords = (await repository.ListReadyKeywordsAsync(cancellationToken))
            .Where(keyword => keyword.ScoringVersion == LexicalScorer.Version)
            .ToList();
        if (keywords.Count == 0) return false;

        var now = clock.GetUtcNow();
        var articles = await repository.ListArticlesAsync(
            keywords.Min(keyword => keyword.ScoredThroughArticleId),
            now - collection.Value.RetentionWindow,
            BatchSize,
            cancellationToken);

        // An id is given out before the article is committed, so with sources stored in parallel a later id may be
        // visible before an earlier one. Moving a cursor past it would skip the earlier article forever, so the batch
        // stops at the first article that may still have an earlier one being stored.
        var settled = articles.TakeWhile(article => article.CollectedAt <= now - SettleDelay).ToList();
        if (settled.Count == 0) return false;

        var batch = Score(settled, keywords);
        if (await repository.TrySaveAsync(batch.Scores, cancellationToken) == SaveKeywordResult.Stale)
        {
            LogDiscarded(logger);
            return false;
        }

        pass.Add(settled.Count, batch);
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
                var score = LexicalScorer.Score(text, CloudOf(keyword, article.Language));
                pairs++;
                scored.Add(keyword.Id);
                if (score.IsStored) scores.Add(ArticleKeywordScore.Record(article.Id, keyword.Id, score));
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
        Message = "Keyword {KeywordId}: scores of version {PreviousVersion} deleted; scoring again with version "
            + "{Version}")]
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
