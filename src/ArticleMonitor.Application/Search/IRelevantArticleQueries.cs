using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Search;

/// <summary>Read side of the stored relevance: the articles of a keyword, for whoever consults them.</summary>
public interface IRelevantArticleQueries
{
    /// <summary>
    /// Up to <paramref name="limit"/> articles of the keyword with a relevance of at least
    /// <paramref name="minRelevance"/>, most recently collected first, starting before
    /// <paramref name="beforeArticleId"/>.
    /// </summary>
    Task<RelevantArticlePage> ListAsync(
        int keywordId,
        decimal minRelevance,
        long? beforeArticleId,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="limit"/> articles of the keyword with a relevance of at least
    /// <paramref name="minRelevance"/>, after <paramref name="afterArticleId"/>, oldest first.
    /// </summary>
    Task<IReadOnlyList<RelevantArticle>> ListAfterAsync(
        int keywordId,
        decimal minRelevance,
        long afterArticleId,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// The <paramref name="limit"/> most relevant articles of the keyword with a relevance of at least
    /// <paramref name="minRelevance"/>, up to <paramref name="throughArticleId"/>; the newest first on a tie.
    /// </summary>
    Task<IReadOnlyList<RelevantArticle>> ListMostRelevantAsync(
        int keywordId,
        decimal minRelevance,
        long throughArticleId,
        int limit,
        CancellationToken cancellationToken);
}

/// <param name="Excerpt">The start of the lead, by <see cref="ArticleExcerpt.From"/>.</param>
/// <param name="Source">The source's name, e.g. <c>BBC News Brasil</c>.</param>
public sealed record RelevantArticle(
    long ArticleId,
    string Url,
    string Title,
    string? Excerpt,
    string Source,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CollectedAt,
    decimal Relevance,
    decimal Lexical,
    decimal Semantic,
    IReadOnlyList<TermMatch> Matches);

/// <summary>A page of articles. <see cref="NextBeforeId"/> is null on the last page.</summary>
public sealed record RelevantArticlePage(IReadOnlyList<RelevantArticle> Items, long? NextBeforeId);
