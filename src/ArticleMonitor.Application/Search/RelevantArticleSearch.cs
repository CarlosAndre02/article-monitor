using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Search;

public abstract record SearchResult
{
    private SearchResult()
    {
    }

    /// <param name="Keyword">The keyword's text, as registered.</param>
    /// <param name="MinRelevance">The threshold applied: the one asked for, or the default.</param>
    public sealed record Found(string Keyword, RelevantArticlePage Page, decimal MinRelevance) : SearchResult;

    public sealed record KeywordNotFound : SearchResult;

    /// <summary>The keyword has no term cloud yet, so no article was scored for it.</summary>
    public sealed record KeywordNotReady : SearchResult;
}

/// <summary>Lists the articles of a keyword above a relevance threshold, most recently collected first.</summary>
public sealed class RelevantArticleSearch(
    IKeywordQueries keywords,
    IRelevantArticleQueries articles,
    IOptions<SearchOptions> options)
{
    public const decimal MinRelevance = 0m;
    public const decimal MaxRelevance = 1m;

    /// <param name="minRelevance">From 0 to 1; the configured default when null.</param>
    public async Task<SearchResult> SearchAsync(
        int keywordId,
        decimal? minRelevance,
        long? beforeArticleId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (minRelevance is < MinRelevance or > MaxRelevance)
            throw new ArgumentOutOfRangeException(nameof(minRelevance), minRelevance, "Use 0 to 1.");

        var keyword = await keywords.FindAsync(keywordId, cancellationToken);
        if (keyword is null) return new SearchResult.KeywordNotFound();
        if (keyword.Keyword.Status != KeywordStatus.Ready) return new SearchResult.KeywordNotReady();

        var threshold = minRelevance ?? options.Value.DefaultMinRelevance;
        var page = await articles.ListAsync(keywordId, threshold, beforeArticleId, limit, cancellationToken);
        return new SearchResult.Found(keyword.Keyword.Text, page, threshold);
    }
}
