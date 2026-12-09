using System.Diagnostics;
using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Scoring;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Embeddings;

public enum EmbeddingRunResult
{
    /// <summary>Everything due was embedded, or is left to the next run for a reason other than the model.</summary>
    Completed,

    /// <summary>The model failed: the rest waits, and the scoring with it.</summary>
    Failed,
}

public interface IEmbeddingGeneration
{
    /// <summary>
    /// Embeds the ready keywords and then the articles of the retention window that have no embedding yet.
    /// </summary>
    Task<EmbeddingRunResult> RunAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Embeds what the relevance compares (ADR 0012): each ready keyword, then the articles in id order, batch by batch.
/// The scoring waits for both, so a failure of the model stops the run instead of skipping anything: the next run
/// starts over from what is still missing.
/// </summary>
public sealed partial class EmbeddingGeneration(
    IServiceScopeFactory scopeFactory,
    ITextEmbedder embedder,
    IOptions<CollectionOptions> collection,
    TimeProvider clock,
    ILogger<EmbeddingGeneration> logger) : IEmbeddingGeneration
{
    /// <summary>A few seconds on the CPU: a failure loses little work.</summary>
    internal const int BatchSize = 32;

    public async Task<EmbeddingRunResult> RunAsync(CancellationToken cancellationToken)
    {
        if (!await EmbedKeywordsAsync(cancellationToken)) return EmbeddingRunResult.Failed;

        while (true)
        {
            var batch = await EmbedNextArticlesAsync(cancellationToken);
            if (batch == BatchOutcome.Failed) return EmbeddingRunResult.Failed;
            if (batch == BatchOutcome.NothingLeft) return EmbeddingRunResult.Completed;
        }
    }

    /// <summary>One keyword per scope: a save that loses a race clears what the scope tracks.</summary>
    private async Task<bool> EmbedKeywordsAsync(CancellationToken cancellationToken)
    {
        var processed = new HashSet<int>();
        while (true)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IEmbeddingRepository>();

            // A keyword whose save was discarded waits for the next run, so a run always ends.
            var keyword = (await repository.ListKeywordsToEmbedAsync(embedder.Model, cancellationToken))
                .FirstOrDefault(keyword => !processed.Contains(keyword.Id));
            if (keyword is null) return true;

            processed.Add(keyword.Id);
            var started = Stopwatch.GetTimestamp();
            try
            {
                keyword.CompleteEmbedding(
                    await embedder.EmbedQueryAsync(EmbeddingQuery.For(keyword), cancellationToken), embedder.Model);
            }
            catch (EmbeddingException exception)
            {
                LogKeywordFailed(logger, keyword.Id, exception.Reason, Stopwatch.GetElapsedTime(started), exception);
                return false;
            }

            if (await repository.TrySaveKeywordAsync(keyword, cancellationToken) == SaveKeywordResult.Stale)
            {
                LogKeywordDiscarded(logger, keyword.Id);
                continue;
            }

            LogKeywordEmbedded(logger, keyword.Id, embedder.Model, Stopwatch.GetElapsedTime(started));
        }
    }

    private async Task<BatchOutcome> EmbedNextArticlesAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IEmbeddingRepository>();

        var now = clock.GetUtcNow();
        var articles = await repository.ListArticlesToEmbedAsync(
            embedder.Model, now - collection.Value.RetentionWindow, BatchSize, cancellationToken);

        // The last embedded id is the next run's starting point: it must never pass an earlier id still being stored.
        var settled = articles.TakeWhile(article => ArticleSettling.IsSettled(article.CollectedAt, now)).ToList();
        if (settled.Count == 0) return BatchOutcome.NothingLeft;

        var started = Stopwatch.GetTimestamp();
        IReadOnlyList<Embedding> vectors;
        try
        {
            vectors = await embedder.EmbedArticlesAsync(
                [.. settled.Select(article => new ArticleText(article.Title, article.Lead))], cancellationToken);
        }
        catch (EmbeddingException exception)
        {
            LogArticlesFailed(logger, settled.Count, exception.Reason, Stopwatch.GetElapsedTime(started), exception);
            return BatchOutcome.Failed;
        }

        var embeddings = settled
            .Zip(vectors, (article, vector) => ArticleEmbedding.Record(article.Id, vector, embedder.Model))
            .ToList();
        if (await repository.TrySaveArticlesAsync(embeddings, cancellationToken) == SaveKeywordResult.Stale)
        {
            // An article was removed meanwhile: the next run reads the batch again, without it.
            LogArticlesDiscarded(logger);
            return BatchOutcome.NothingLeft;
        }

        LogArticlesEmbedded(logger, embeddings.Count, embedder.Model, Stopwatch.GetElapsedTime(started));
        return BatchOutcome.Embedded;
    }

    private enum BatchOutcome
    {
        Embedded,
        NothingLeft,
        Failed,
    }

    [LoggerMessage(
        Level = LogLevel.Information, Message = "Embedded {Articles} articles with {Model} in {Elapsed}")]
    private static partial void LogArticlesEmbedded(ILogger logger, int articles, string model, TimeSpan elapsed);

    [LoggerMessage(
        Level = LogLevel.Information, Message = "Embedded keyword {KeywordId} with {Model} in {Elapsed}")]
    private static partial void LogKeywordEmbedded(ILogger logger, int keywordId, string model, TimeSpan elapsed);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Embedding {Articles} articles failed ({Reason}) after {Elapsed}; the articles and their scoring "
            + "wait for the next run")]
    private static partial void LogArticlesFailed(
        ILogger logger, int articles, EmbeddingFailure reason, TimeSpan elapsed, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Embedding keyword {KeywordId} failed ({Reason}) after {Elapsed}; it and its scoring wait for the "
            + "next run")]
    private static partial void LogKeywordFailed(
        ILogger logger, int keywordId, EmbeddingFailure reason, TimeSpan elapsed, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Keyword {KeywordId} changed or was removed while being embedded; the embedding is discarded")]
    private static partial void LogKeywordDiscarded(ILogger logger, int keywordId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "An article was removed while being embedded; the batch is embedded again")]
    private static partial void LogArticlesDiscarded(ILogger logger);
}
