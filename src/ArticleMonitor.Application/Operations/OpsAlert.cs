using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Application.Operations;

/// <summary>
/// Something a person must act on. Carries counters and names from the code or from the people who registered
/// them, never text from the sources, which is untrusted.
/// </summary>
public abstract record OpsAlert;

/// <summary>A run that failed, may have missed articles or read them badly.</summary>
public sealed record CollectionRunAlert(
    string Source,
    long RunId,
    RunStatus Status,
    bool PossibleGap,
    bool DegradedContent,
    int Discovered,
    int Added,
    int Failures,
    int BlockedByRobots,
    int ExtractionFallbacks,
    int LeadOnly) : OpsAlert
{
    public static CollectionRunAlert Of(string source, CollectionRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        return new CollectionRunAlert(
            source,
            run.Id,
            run.Status,
            run.PossibleGap,
            run.DegradedContent,
            run.Discovered,
            run.Added,
            run.Failures,
            run.BlockedByRobots,
            run.ExtractionFallbacks,
            run.LeadOnly);
    }
}

/// <summary>A keyword whose term cloud failed on every attempt: it gets no articles until generated again.</summary>
public sealed record KeywordFailedAlert(int KeywordId, string Keyword, GenerationFailure? Reason, int Attempts)
    : OpsAlert
{
    public static KeywordFailedAlert Of(Keyword keyword)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        return new KeywordFailedAlert(keyword.Id, keyword.Text, keyword.FailureReason, keyword.GenerationAttempts);
    }
}

/// <summary>The embedding failed this many times in a row: new articles and keywords are not scored.</summary>
public sealed record EmbeddingStalledAlert(int Failures) : OpsAlert;

/// <summary>The embedding works again after a stall.</summary>
public sealed record EmbeddingRecoveredAlert(int Failures) : OpsAlert;

/// <summary>The retention failed this many times in a row: the database keeps growing.</summary>
public sealed record RetentionFailedAlert(int Failures) : OpsAlert;
