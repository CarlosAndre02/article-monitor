namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The stored relevance of an article for a keyword, with its lexical and semantic parts. Only pairs with a lexical
/// score of at least <see cref="LexicalScore.MinStored"/> are stored, so the table grows with the matches, not with
/// articles × keywords.
/// </summary>
public sealed class ArticleKeywordScore
{
    private readonly List<TermMatch> _matches;

    private ArticleKeywordScore(long articleId, int keywordId, RelevanceScore score)
    {
        ArticleId = articleId;
        KeywordId = keywordId;
        Relevance = score.Value;
        Lexical = score.Lexical.Value;
        Semantic = score.Semantic;
        _matches = [.. score.Lexical.Matches];
    }

    // Used by EF Core.
    private ArticleKeywordScore() => _matches = [];

    public long ArticleId { get; private set; }

    public int KeywordId { get; private set; }

    /// <summary>From 0 to 1, with two decimals.</summary>
    public decimal Relevance { get; private set; }

    /// <summary>From <see cref="LexicalScore.MinStored"/> to 1, with two decimals.</summary>
    public decimal Lexical { get; private set; }

    /// <summary>From 0 to 1, with two decimals.</summary>
    public decimal Semantic { get; private set; }

    /// <summary>The positive terms found, the strongest evidence first.</summary>
    public IReadOnlyList<TermMatch> Matches => _matches;

    public static ArticleKeywordScore Record(long articleId, int keywordId, RelevanceScore score)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (!score.IsStored)
        {
            throw new ArgumentException(
                $"A lexical score below {LexicalScore.MinStored} is not stored.", nameof(score));
        }

        return new ArticleKeywordScore(articleId, keywordId, score);
    }
}
