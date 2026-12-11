using ArticleMonitor.Domain.Collection;

namespace ArticleMonitor.Application.Operations;

/// <summary>Read side of the operation: how the collection and the pipeline after it are doing.</summary>
public interface IOperationsQueries
{
    Task<OperationsStatus> GetStatusAsync(CancellationToken cancellationToken);
}

/// <param name="Sources">Every source registered, by key.</param>
/// <param name="ArticlesAwaitingEmbedding">
/// Articles collected after the newest one embedded: they wait for the embedding, and so does their score.
/// </param>
public sealed record OperationsStatus(
    IReadOnlyList<SourceStatus> Sources,
    KeywordCounts Keywords,
    int ArticlesAwaitingEmbedding);

/// <param name="LastRun">The source's latest run, whatever its outcome; null when it never ran.</param>
public sealed record SourceStatus(string Source, bool IsEnabled, RunSummary? LastRun);

public sealed record RunSummary(
    long Id,
    RunStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    int Added,
    int Failures,
    bool PossibleGap,
    bool DegradedContent);

public sealed record KeywordCounts(int Ready, int Pending, int Failed);
