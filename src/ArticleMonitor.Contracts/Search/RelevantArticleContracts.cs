namespace ArticleMonitor.Contracts.Search;

/// <param name="Keyword">The keyword's text, as registered.</param>
/// <param name="Items">Most recently collected first.</param>
/// <param name="NextAfter">Pass it as <c>after</c> to read the next page. Null on the last page.</param>
/// <param name="MinRelevance">The threshold applied: the one asked for, or the API's default.</param>
public sealed record RelevantArticlePageResponse(
    string Keyword,
    IReadOnlyList<RelevantArticleResponse> Items,
    long? NextAfter,
    decimal MinRelevance);

/// <param name="Title">As published by the source: untrusted text, to be escaped before it is shown.</param>
/// <param name="Excerpt">The start of the lead, cut at a word; null when the article has no lead. Untrusted.</param>
/// <param name="Source">The source's name, e.g. <c>BBC News Brasil</c>.</param>
/// <param name="Relevance">From 0 to 1: the lexical and semantic parts combined.</param>
/// <param name="Matches">The terms found, the strongest evidence first.</param>
public sealed record RelevantArticleResponse(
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
    IReadOnlyList<TermMatchResponse> Matches);

/// <summary>How many times a term appeared in each field of the article.</summary>
public sealed record TermMatchResponse(string Term, int Title, int Lead, int Body);
