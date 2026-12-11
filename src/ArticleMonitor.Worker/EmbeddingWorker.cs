using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Operations;

namespace ArticleMonitor.Worker;

/// <summary>
/// Embeds the ready keywords and the new articles. Checks every few seconds while the model answers; when it fails,
/// waits longer after each failure in a row, so a model that is off is not called every few seconds. The scoring
/// waits for the embeddings meanwhile; the collection and the cloud generation go on. A stall raises one alert,
/// and so does the recovery after it.
/// </summary>
public sealed partial class EmbeddingWorker(
    IEmbeddingGeneration generation,
    TimeProvider clock,
    IOpsAlerts alerts,
    ILogger<EmbeddingWorker> logger) : BackgroundService
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(10);

    /// <summary>From here on the scoring has been stalled long enough for someone to act.</summary>
    internal const int FailuresBeforeError = 5;

    private int _failuresInARow;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (true)
        {
            var wait = await TickAsync(stoppingToken);
            await Task.Delay(wait, clock, stoppingToken);
        }
    }

    /// <summary>Runs the embedding once. Returns how long to wait before the next run.</summary>
    internal async Task<TimeSpan> TickAsync(CancellationToken cancellationToken)
    {
        if (await TryRunAsync(cancellationToken))
        {
            if (_failuresInARow > 0) LogRecovered(logger, _failuresInARow);
            if (_failuresInARow >= FailuresBeforeError)
                await alerts.SendAsync(new EmbeddingRecoveredAlert(_failuresInARow), cancellationToken);

            _failuresInARow = 0;
            return CheckInterval;
        }

        _failuresInARow++;
        var wait = WaitAfter(_failuresInARow);
        if (_failuresInARow >= FailuresBeforeError) LogStalled(logger, _failuresInARow, wait);
        else LogRetrying(logger, _failuresInARow, wait);

        if (_failuresInARow == FailuresBeforeError)
            await alerts.SendAsync(new EmbeddingStalledAlert(_failuresInARow), cancellationToken);

        return wait;
    }

    /// <summary>
    /// Doubles from <see cref="CheckInterval"/> with each failure in a row, up to <see cref="MaxWait"/>.
    /// </summary>
    internal static TimeSpan WaitAfter(int failuresInARow)
    {
        var doublings = Math.Min(failuresInARow - 1, 16);
        var wait = CheckInterval * Math.Pow(2, doublings);
        return wait < MaxWait ? wait : MaxWait;
    }

    private async Task<bool> TryRunAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await generation.RunAsync(cancellationToken) == EmbeddingRunResult.Completed;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Usually the database is not reachable yet (e.g. right after boot).
            LogRunFailed(logger, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Embedding failed unexpectedly")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Embedding failed {Failures} times in a row; retrying in {Wait}")]
    private static partial void LogRetrying(ILogger logger, int failures, TimeSpan wait);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Embedding failed {Failures} times in a row, so new articles and keywords are not scored; "
            + "retrying in {Wait}")]
    private static partial void LogStalled(ILogger logger, int failures, TimeSpan wait);

    [LoggerMessage(Level = LogLevel.Information, Message = "Embedding works again after {Failures} failed runs")]
    private static partial void LogRecovered(ILogger logger, int failures);
}
