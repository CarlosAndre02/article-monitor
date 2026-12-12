namespace ArticleMonitor.Domain.Sources;

/// <summary>
/// Runtime state of a news source. Its definition (hosts, language, feeds) lives in the source module code.
/// </summary>
public sealed class Source
{
    public const int NameMaxLength = 100;

    private Source(SourceKey key, string name)
    {
        Key = key;
        Name = CheckedName(name);
        IsEnabled = true;
    }

    // Used by EF Core.
    private Source()
    {
        Key = null!;
        Name = null!;
    }

    public int Id { get; private set; }

    public SourceKey Key { get; private set; }

    /// <summary>The name people read, e.g. "BBC News Brasil"; copied from the module's definition.</summary>
    public string Name { get; private set; }

    public bool IsEnabled { get; private set; }

    /// <summary>Start of the last run that reached its end; scheduled slots after it count as missed.</summary>
    public DateTimeOffset? LastCompletedRunStartedAt { get; private set; }

    /// <summary>Newest publication date seen by completed runs. Discovery stops a little before it.</summary>
    public DateTimeOffset? Watermark { get; private set; }

    /// <summary>Adapter-specific state (feed ETags, pagination cursors), opaque to the core.</summary>
    public string? DiscoveryState { get; private set; }

    public static Source Register(SourceKey key, string name) => new(key, name);

    /// <summary>The module's definition may rename the source between versions.</summary>
    public void Rename(string name) => Name = CheckedName(name);

    public void CompleteRun(DateTimeOffset runStartedAt, DateTimeOffset? newestPublishedAt, string? discoveryState)
    {
        LastCompletedRunStartedAt = runStartedAt;
        DiscoveryState = discoveryState;

        if (newestPublishedAt is null || newestPublishedAt <= Watermark) return;
        Watermark = newestPublishedAt;
    }

    /// <summary>
    /// A failed run still counts for scheduling, but keeps watermark and discovery state,
    /// so the next run covers the same window.
    /// </summary>
    public void RecordFailedRun(DateTimeOffset runStartedAt) => LastCompletedRunStartedAt = runStartedAt;

    private static string CheckedName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var trimmed = name.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, NameMaxLength, nameof(name));
        return trimmed;
    }
}
