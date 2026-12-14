using ArticleMonitor.Application.Channels;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence.Queries;

internal sealed class KeywordQueries(ArticleMonitorDbContext db) : IKeywordQueries
{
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
        // The one row past the limit tells whether another page exists, without counting. The channel is a seek on
        // its table's key, which is the keyword's.
        var rows = await (
                from keyword in keywords
                join channel in db.KeywordChannels on keyword.Id equals channel.KeywordId into linked
                from channel in linked.DefaultIfEmpty()
                orderby keyword.Id
                select new KeywordSummary(
                    keyword.Id,
                    keyword.Text,
                    keyword.Description,
                    keyword.Status,
                    keyword.RegisteredAt,
                    channel == null
                        ? null
                        : new KeywordChannelSummary(
                            channel.ChannelId,
                            channel.MinRelevance,
                            channel.LinkedAt,
                            channel.PausedAt,
                            channel.PauseReason)))
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var items = rows.Take(limit).ToList();
        return new KeywordPage(items, rows.Count > limit ? items[^1].Id : null);
    }

    // One keyword with at most TermCloud.MaxTerms terms: loading the entity costs no more than projecting it.
    public async Task<KeywordDetails?> FindAsync(int id, CancellationToken cancellationToken)
    {
        var keyword = await db.Keywords.AsNoTracking()
            .SingleOrDefaultAsync(keyword => keyword.Id == id, cancellationToken);
        if (keyword is null) return null;

        var channel = await db.KeywordChannels.AsNoTracking()
            .SingleOrDefaultAsync(channel => channel.KeywordId == id, cancellationToken);

        return new KeywordDetails(
            KeywordSummary.Of(keyword, channel is null ? null : KeywordChannelSummary.Of(channel)),
            keyword.Terms,
            keyword.GenerationAttempts,
            keyword.FailureReason,
            keyword.CloudModel,
            keyword.CloudGeneratedAt);
    }
}
