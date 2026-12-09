namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The stored lexical score of an article for a keyword. Only scores of at least <see cref="LexicalScore.MinStored"/>
/// are stored, so the table grows with the matches, not with articles × keywords.
/// </summary>
public sealed class ArticleKeywordScore
{
    private readonly List<TermMatch> _matches;

    private ArticleKeywordScore(long articleId, int keywordId, decimal value, List<TermMatch> matches)
    {
        ArticleId = articleId;
        KeywordId = keywordId;
        Value = value;
        _matches = matches;
    }

    // Used by EF Core.
    private ArticleKeywordScore() => _matches = [];

    public long ArticleId { get; private set; }

    public int KeywordId { get; private set; }

    /// <summary>From <see cref="LexicalScore.MinStored"/> to 1, with two decimals.</summary>
    public decimal Value { get; private set; }

    /// <summary>The positive terms found, the strongest evidence first.</summary>
    public IReadOnlyList<TermMatch> Matches => _matches;

    public static ArticleKeywordScore Record(long articleId, int keywordId, LexicalScore score)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (!score.IsStored)
            throw new ArgumentException($"A score below {LexicalScore.MinStored} is not stored.", nameof(score));

        return new ArticleKeywordScore(articleId, keywordId, score.Value, [.. score.Matches]);
    }
}
