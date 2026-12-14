using ArticleMonitor.Application.Search;
using ArticleMonitor.Domain.Scoring;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence.Queries;

/// <summary>
/// Every read seeks the clustered key (KeywordId, ArticleId) of the keyword's scores, filters the threshold on the
/// way and joins the page with its articles. The article text stays out: it is large and compressed, and a result
/// shows only the lead.
/// </summary>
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

        var scores = Scores(keywordId, minRelevance);
        if (beforeArticleId is { } before) scores = scores.Where(score => score.ArticleId < before);

        // The key read backwards: the article ids grow with the collection, so this is the newest first. Keyset
        // paging, as in the keywords; the one row past the limit tells whether another page exists.
        var rows = await ReadAsync(
            scores.OrderByDescending(score => score.ArticleId).Take(limit + 1),
            articles => articles.OrderByDescending(article => article.ArticleId),
            cancellationToken);

        var items = rows.Take(limit).ToList();
        return new RelevantArticlePage(items, rows.Count > limit ? items[^1].ArticleId : null);
    }

    public async Task<IReadOnlyList<RelevantArticle>> ListAfterAsync(
        int keywordId,
        decimal minRelevance,
        long afterArticleId,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await ReadAsync(
            Scores(keywordId, minRelevance)
                .Where(score => score.ArticleId > afterArticleId)
                .OrderBy(score => score.ArticleId)
                .Take(limit),
            articles => articles.OrderBy(article => article.ArticleId),
            cancellationToken);
    }

    // Sorts every score of the keyword up to the article, a few hundred rows: it runs once per linked channel.
    public async Task<IReadOnlyList<RelevantArticle>> ListMostRelevantAsync(
        int keywordId,
        decimal minRelevance,
        long throughArticleId,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await ReadAsync(
            Scores(keywordId, minRelevance)
                .Where(score => score.ArticleId <= throughArticleId)
                .OrderByDescending(score => score.Relevance)
                .ThenByDescending(score => score.ArticleId)
                .Take(limit),
            articles => articles
                .OrderByDescending(article => article.Relevance)
                .ThenByDescending(article => article.ArticleId),
            cancellationToken);
    }

    private IQueryable<ArticleKeywordScore> Scores(int keywordId, decimal minRelevance) =>
        db.ArticleKeywordScores.AsNoTracking()
            .Where(score => score.KeywordId == keywordId && score.Relevance >= minRelevance);

    /// <param name="page">Ordered and limited: the join keeps neither, so <paramref name="order"/> restores it.</param>
    private async Task<List<RelevantArticle>> ReadAsync(
        IQueryable<ArticleKeywordScore> page,
        Func<IEnumerable<RelevantArticle>, IEnumerable<RelevantArticle>> order,
        CancellationToken cancellationToken)
    {
        var rows = await page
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
            .Join(db.Sources, row => row.SourceId, source => source.Id, (row, source) => new { Row = row, source.Name })
            .ToListAsync(cancellationToken);

        return [.. order(rows.Select(row => new RelevantArticle(
            row.Row.Score.ArticleId,
            row.Row.Url,
            row.Row.Title,
            ArticleExcerpt.From(row.Row.Lead),
            row.Name,
            row.Row.PublishedAt,
            row.Row.CollectedAt,
            row.Row.Score.Relevance,
            row.Row.Score.Lexical,
            row.Row.Score.Semantic,
            row.Row.Score.Matches)))];
    }
}
