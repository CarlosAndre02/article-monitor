using System.Linq.Expressions;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence;

internal sealed class KeywordQueries(ArticleMonitorDbContext db) : IKeywordQueries
{
    private static readonly Expression<Func<Keyword, KeywordSummary>> ToSummary = keyword =>
        new KeywordSummary(keyword.Id, keyword.Text, keyword.Description, keyword.Status, keyword.RegisteredAt);

    public async Task<KeywordPage> ListAsync(
        int? afterId, int limit, string? keyPrefix, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var keywords = db.Keywords.AsNoTracking();
        if (afterId is { } after) keywords = keywords.Where(keyword => keyword.Id > after);

        // LIKE 'prefix%' with the wildcards in the prefix escaped: a seek on the unique index of the key.
        if (!string.IsNullOrEmpty(keyPrefix))
            keywords = keywords.Where(keyword => keyword.ComparisonKey.StartsWith(keyPrefix));

        // Keyset paging on the clustered key: reads only the rows returned, however deep the page.
        // The one row past the limit tells whether another page exists, without counting.
        var rows = await keywords
            .OrderBy(keyword => keyword.Id)
            .Take(limit + 1)
            .Select(ToSummary)
            .ToListAsync(cancellationToken);

        var items = rows.Take(limit).ToList();
        return new KeywordPage(items, rows.Count > limit ? items[^1].Id : null);
    }

    // One keyword with at most TermCloud.MaxTerms terms: loading the entity costs no more than projecting it.
    public async Task<KeywordDetails?> FindAsync(int id, CancellationToken cancellationToken)
    {
        var keyword = await db.Keywords.AsNoTracking()
            .SingleOrDefaultAsync(keyword => keyword.Id == id, cancellationToken);

        return keyword is null
            ? null
            : new KeywordDetails(
                KeywordSummary.Of(keyword),
                keyword.Terms,
                keyword.GenerationAttempts,
                keyword.FailureReason,
                keyword.CloudModel,
                keyword.CloudGeneratedAt);
    }
}
