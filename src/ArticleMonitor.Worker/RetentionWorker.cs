using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Retention;

namespace ArticleMonitor.Worker;

/// <summary>
/// Runs the retention on start and then once a day. Wall-clock time is checked every hour because long timers stop
/// counting while the machine sleeps. A run that fails is retried at the next check; the third failure in a row
/// raises one alert, since right after boot the database may not be reachable yet. Running again changes nothing
/// already done, so the last run is only kept in memory.
/// </summary>
public sealed partial class RetentionWorker(
    IArticleRetention retention,
    TimeProvider clock,
    IOpsAlerts alerts,
    ILogger<RetentionWorker> logger) : BackgroundService
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);
    internal static readonly TimeSpan RunInterval = TimeSpan.FromDays(1);

    internal const int FailuresBeforeAlert = 3;

    // Null until a run succeeds.
    private DateTimeOffset? _nextRunAt;
    private int _failuresInARow;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval, clock);
        do
        {
            await TickAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_nextRunAt is { } nextRunAt && clock.GetUtcNow() < nextRunAt) return;

        try
        {
            await retention.RunAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _failuresInARow++;
            LogRunFailed(logger, exception, _failuresInARow);
            if (_failuresInARow == FailuresBeforeAlert)
                await alerts.SendAsync(new RetentionFailedAlert(_failuresInARow), cancellationToken);

            return;
        }

        _failuresInARow = 0;
        _nextRunAt = clock.GetUtcNow() + RunInterval;
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Retention failed {Failures} times in a row; retrying at the next check")]
    private static partial void LogRunFailed(ILogger logger, Exception exception, int failures);
}
