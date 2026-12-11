namespace ArticleMonitor.Domain.Articles;

/// <summary>
/// How long an article keeps its text, its embedding and its row, counted from its collection. Within the window it
/// keeps everything. After it, an article relevant to no keyword expires (loses text and embedding); a relevant one
/// expires after the window and the relevant grace. Every article is removed after both graces as well. The graces
/// add up, so the cutoffs are always in that order.
/// </summary>
public sealed record RetentionPolicy
{
    public RetentionPolicy(TimeSpan window, TimeSpan relevantGrace, TimeSpan metadataGrace, decimal minRelevance)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(window, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(relevantGrace, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(metadataGrace, TimeSpan.Zero);
        if (minRelevance is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(minRelevance), minRelevance, "The relevance must be from 0 to 1.");
        }

        Window = window;
        RelevantGrace = relevantGrace;
        MetadataGrace = metadataGrace;
        MinRelevance = minRelevance;
    }

    public TimeSpan Window { get; }

    public TimeSpan RelevantGrace { get; }

    public TimeSpan MetadataGrace { get; }

    /// <summary>
    /// An article with this relevance or more for some keyword keeps its text for the relevant grace.
    /// </summary>
    public decimal MinRelevance { get; }

    /// <summary>Articles collected before it expire, unless relevant.</summary>
    public DateTimeOffset ContentCutoff(DateTimeOffset now) => now - Window;

    /// <summary>Articles collected before it expire, relevant or not.</summary>
    public DateTimeOffset RelevantContentCutoff(DateTimeOffset now) => ContentCutoff(now) - RelevantGrace;

    /// <summary>Articles collected before it are removed.</summary>
    public DateTimeOffset DeletionCutoff(DateTimeOffset now) => RelevantContentCutoff(now) - MetadataGrace;
}
