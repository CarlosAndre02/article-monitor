namespace ArticleMonitor.Contracts.Operations;

/// <param name="Sources">Every source registered, by key.</param>
/// <param name="ArticlesAwaitingEmbedding">
/// Articles collected after the newest one embedded; their relevance waits for the embedding.
/// </param>
public sealed record StatusResponse(
    IReadOnlyList<SourceStatusResponse> Sources,
    KeywordCountsResponse Keywords,
    int ArticlesAwaitingEmbedding);

/// <param name="LastRun">The latest run, whatever its outcome; null when the source never ran.</param>
public sealed record SourceStatusResponse(string Source, bool IsEnabled, RunSummaryResponse? LastRun);

/// <param name="Status">
/// <c>Running</c>, <c>Succeeded</c>, <c>PartiallySucceeded</c>, <c>Failed</c> or <c>Interrupted</c>.
/// </param>
/// <param name="PossibleGap">The run may have missed articles published since the one before.</param>
/// <param name="DegradedContent">Too many new articles were not read by the source's own extractor.</param>
public sealed record RunSummaryResponse(
    long Id,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int Added,
    int Failures,
    bool PossibleGap,
    bool DegradedContent);

public sealed record KeywordCountsResponse(int Ready, int Pending, int Failed);
