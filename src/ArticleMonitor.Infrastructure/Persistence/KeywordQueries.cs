using System.Linq.Expressions;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence;

internal sealed class KeywordQueries(ArticleMonitorDbContext db) : IKeywordQueries
{
    private static readonly Expression<Func<Keyword, KeywordSummary>> ToSummary = keyword =>
        new KeywordSummary(keyword.Id, keyword.Text, keyword.Description, keyword.Status, keyword.RegisteredAt);

    public async Task<KeywordPage> ListAsync(int? afterId, int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var keywords = db.Keywords.AsNoTracking();
        if (afterId is { } after) keywords = keywords.Where(keyword => keyword.Id > after);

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

    public async Task<KeywordSummary?> FindAsync(int id, CancellationToken cancellationToken) =>
        await db.Keywords.AsNoTracking()
            .Where(keyword => keyword.Id == id)
            .Select(ToSummary)
            .SingleOrDefaultAsync(cancellationToken);
}
