using ArticleMonitor.Application.Operations;
using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence.Queries;

internal sealed class OperationsQueries(ArticleMonitorDbContext db) : IOperationsQueries
{
    private const long PageBytes = 8 * 1024;

    private const string LogFileType = "LOG";

    public async Task<OperationsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        new(
            await ListSourcesAsync(cancellationToken),
            await CountKeywordsAsync(cancellationToken),
            await CountArticlesAwaitingEmbeddingAsync(cancellationToken));

    // SQL Server counts file space in 8 KB pages. Only data (ROWS) and log files exist in this database.
    public async Task<IReadOnlyList<DatabaseFileSize>> GetDatabaseSizeAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQuery<FileSpaceRow>($"""
                SELECT type_desc AS Type,
                       SUM(CAST(size AS bigint)) AS AllocatedPages,
                       SUM(CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) AS UsedPages
                FROM sys.database_files
                WHERE type_desc IN ('ROWS', 'LOG')
                GROUP BY type_desc
                """)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new DatabaseFileSize(
            row.Type == LogFileType ? DatabaseFileKind.Log : DatabaseFileKind.Data,
            row.AllocatedPages * PageBytes,
            row.UsedPages * PageBytes))];
    }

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

    private sealed class FileSpaceRow
    {
        public required string Type { get; init; }

        public long AllocatedPages { get; init; }

        public long UsedPages { get; init; }
    }
}
