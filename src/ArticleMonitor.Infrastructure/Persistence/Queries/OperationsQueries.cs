using ArticleMonitor.Application.Operations;
using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence.Queries;

internal sealed class OperationsQueries(ArticleMonitorDbContext db) : IOperationsQueries
{
    public async Task<OperationsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        new(
            await ListSourcesAsync(cancellationToken),
            await CountKeywordsAsync(cancellationToken),
            await CountArticlesAwaitingEmbeddingAsync(cancellationToken));

    // A handful of sources, each with a TOP 1 seek on the (SourceId, StartedAt) index of the runs.
    private async Task<IReadOnlyList<SourceStatus>> ListSourcesAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Sources.AsNoTracking()
            .Select(source => new
            {
                source.Key,
                source.IsEnabled,
                LastRun = db.CollectionRuns
                    .Where(run => run.SourceId == source.Id)
                    .OrderByDescending(run => run.StartedAt)
                    .ThenByDescending(run => run.Id)
                    .Select(run => new RunSummary(
                        run.Id,
                        run.Status,
                        run.StartedAt,
                        run.FinishedAt,
                        run.Added,
                        run.Failures,
                        run.PossibleGap,
                        run.DegradedContent))
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);

        return [.. rows
            .Select(row => new SourceStatus(row.Key.Value, row.IsEnabled, row.LastRun))
            .OrderBy(source => source.Source, StringComparer.Ordinal)];
    }

    // One row per keyword: a small table.
    private async Task<KeywordCounts> CountKeywordsAsync(CancellationToken cancellationToken)
    {
        var counts = await db.Keywords.AsNoTracking()
            .GroupBy(keyword => keyword.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Status, row => row.Count, cancellationToken);

        return new KeywordCounts(
            counts.GetValueOrDefault(KeywordStatus.Ready),
            counts.GetValueOrDefault(KeywordStatus.Pending),
            counts.GetValueOrDefault(KeywordStatus.Failed));
    }

    // The newest embedded article is the end of the embeddings' key; the count is a range on the articles' key.
    private async Task<int> CountArticlesAwaitingEmbeddingAsync(CancellationToken cancellationToken)
    {
        var newestEmbedded = await db.ArticleEmbeddings.MaxAsync(
            embedding => (long?)embedding.ArticleId, cancellationToken) ?? 0;

        return await db.Articles.CountAsync(article => article.Id > newestEmbedded, cancellationToken);
    }
}
