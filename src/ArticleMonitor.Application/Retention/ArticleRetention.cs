using System.Diagnostics;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Retention;

public sealed record RetentionRunResult(int Expired, int Deleted);

public interface IArticleRetention
{
    /// <summary>Expires and removes, batch by batch, every article past the retention policy.</summary>
    Task<RetentionRunResult> RunAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Applies the <see cref="Domain.Articles.RetentionPolicy"/>. Relevance is read from the stored scores, so an article
/// is judged only once every ready keyword has scored it: a keyword being scored for the first time or again has no
/// scores yet, and judging meanwhile would expire articles it finds relevant. Only expired articles are removed, so
/// none goes without being judged. Running again changes nothing that was done.
/// </summary>
public sealed partial class ArticleRetention(
    IServiceScopeFactory scopeFactory,
    ScoringRule rule,
    IOptions<RetentionOptions> options,
    TimeProvider clock,
    ILogger<ArticleRetention> logger) : IArticleRetention
{
    /// <summary>Below the 5,000 rows at which SQL Server locks the whole table, and a small transaction log.</summary>
    internal const int BatchSize = 1_000;

    public async Task<RetentionRunResult> RunAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var scores = scope.ServiceProvider.GetRequiredService<IScoreRepository>();
        var repository = scope.ServiceProvider.GetRequiredService<IRetentionRepository>();

        var started = Stopwatch.GetTimestamp();
        var policy = options.Value.Policy();
        var now = clock.GetUtcNow();
        var judgedThrough = JudgedThrough(await scores.ListReadyKeywordsAsync(cancellationToken), rule.Version);
        var criteria = new ExpiryCriteria(
            policy.ContentCutoff(now), policy.RelevantContentCutoff(now), policy.MinRelevance, judgedThrough);

        var expired = await InBatchesAsync(
            count => repository.ExpireAsync(criteria, count, cancellationToken));
        var deleted = await InBatchesAsync(
            count => repository.DeleteExpiredAsync(policy.DeletionCutoff(now), count, cancellationToken));
        if (expired > 0) await repository.CompactAsync(cancellationToken);

        LogRun(logger, expired, deleted, judgedThrough, Stopwatch.GetElapsedTime(started));
        return new RetentionRunResult(expired, deleted);
    }

    /// <summary>
    /// The last article every ready keyword has scored with the current rule. A keyword scored with another rule
    /// starts over, so it counts as having scored none. Without ready keywords, every article is judged.
    /// </summary>
    internal static long JudgedThrough(IEnumerable<Keyword> readyKeywords, int ruleVersion) =>
        readyKeywords
            .Select(keyword => keyword.ScoringVersion == ruleVersion ? keyword.ScoredThroughArticleId : 0)
            .DefaultIfEmpty(long.MaxValue)
            .Min();

    private static async Task<int> InBatchesAsync(Func<int, Task<int>> runBatch)
    {
        var total = 0;
        int done;
        do
        {
            done = await runBatch(BatchSize);
            total += done;
        }
        while (done == BatchSize);

        return total;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Retention expired {Expired} and removed {Deleted} articles, judged through article "
            + "{JudgedThroughArticleId}, in {Elapsed}")]
    private static partial void LogRun(
        ILogger logger, int expired, int deleted, long judgedThroughArticleId, TimeSpan elapsed);
}
