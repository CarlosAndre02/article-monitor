using ArticleMonitor.Application.Search;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence;

internal sealed class RelevantArticleQueries(ArticleMonitorDbContext db) : IRelevantArticleQueries
{
    public async Task<RelevantArticlePage> ListAsync(
        int keywordId,
        decimal minRelevance,
        long? beforeArticleId,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var scores = db.ArticleKeywordScores.AsNoTracking()
            .Where(score => score.KeywordId == keywordId && score.Relevance >= minRelevance);
        if (beforeArticleId is { } before) scores = scores.Where(score => score.ArticleId < before);

        // The clustered key (KeywordId, ArticleId) read backwards: the article ids grow with the collection, so this
        // is the newest first, and the threshold filters the rows on the way. Keyset paging, as in the keywords; the
        // one row past the limit tells whether another page exists. The article text stays out: it is large and
        // compressed, and a result shows only the lead.
        var rows = await scores
            .OrderByDescending(score => score.ArticleId)
            .Take(limit + 1)
            .Join(db.Articles, score => score.ArticleId, article => article.Id, (score, article) => new
            {
                Score = score,
                article.Url,
                article.Title,
                article.Lead,
                article.PublishedAt,
                article.CollectedAt,
                article.SourceId,
            })
            .Join(db.Sources, row => row.SourceId, source => source.Id, (row, source) => new { Row = row, source.Key })
            .ToListAsync(cancellationToken);

        var items = rows
            .OrderByDescending(row => row.Row.Score.ArticleId)
            .Take(limit)
            .Select(row => new RelevantArticle(
                row.Row.Score.ArticleId,
                row.Row.Url,
                row.Row.Title,
                ArticleExcerpt.From(row.Row.Lead),
                row.Key.Value,
                row.Row.PublishedAt,
                row.Row.CollectedAt,
                row.Row.Score.Relevance,
                row.Row.Score.Lexical,
                row.Row.Score.Semantic,
                row.Row.Score.Matches))
            .ToList();

        return new RelevantArticlePage(items, rows.Count > limit ? items[^1].ArticleId : null);
    }
}
