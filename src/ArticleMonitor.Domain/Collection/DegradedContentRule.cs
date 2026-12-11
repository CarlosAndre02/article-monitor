namespace ArticleMonitor.Domain.Collection;

/// <summary>
/// When too many new articles of a run were not read by the source's own extractor: the usual sign of a layout
/// change or of pages being blocked. Fallbacks count because a layout change may still produce full articles.
/// </summary>
public sealed record DegradedContentRule
{
    public DegradedContentRule(int minArticles, double maxRate)
    {
        // Below a few articles, one bad page would be too much.
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minArticles);
        if (!(maxRate is > 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(maxRate), maxRate, "The rate must be above 0, up to 1.");

        MinArticles = minArticles;
        MaxRate = maxRate;
    }

    public int MinArticles { get; }

    public double MaxRate { get; }

    public bool IsMetBy(int added, int notReadBySource) =>
        added >= MinArticles && (double)notReadBySource / added > MaxRate;
}
