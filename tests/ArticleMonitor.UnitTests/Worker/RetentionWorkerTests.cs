using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Retention;
using ArticleMonitor.UnitTests.Application;
using ArticleMonitor.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Worker;

public class RetentionWorkerTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero));
    private readonly ScriptedRetention _retention = new();
    private readonly RecordingOpsAlerts _alerts = new();
    private readonly RecordingLogger<RetentionWorker> _logger = new();
    private readonly RetentionWorker _worker;

    public RetentionWorkerTests() => _worker = new RetentionWorker(_retention, _clock, _alerts, _logger);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Runs_on_start_and_then_once_a_day()
    {
        await _worker.TickAsync(Ct);
        Assert.Equal(1, _retention.Runs);

        _clock.Advance(RetentionWorker.RunInterval - TimeSpan.FromMinutes(1));
        await _worker.TickAsync(Ct);
        Assert.Equal(1, _retention.Runs);

        _clock.Advance(TimeSpan.FromMinutes(1));
        await _worker.TickAsync(Ct);
        Assert.Equal(2, _retention.Runs);
    }

    [Fact]
    public async Task A_failed_run_is_retried_at_the_next_check()
    {
        _retention.FailuresLeft = 1;

        await _worker.TickAsync(Ct);
        await _worker.TickAsync(Ct);

        Assert.Equal(2, _retention.Runs);
        Assert.Equal(
            (LogLevel.Error, "Retention failed 1 times in a row; retrying at the next check"), _logger.Entries[0]);
        Assert.Empty(_alerts.Sent);
    }

    [Fact]
    public async Task The_third_failure_in_a_row_raises_one_alert()
    {
        _retention.FailuresLeft = RetentionWorker.FailuresBeforeAlert + 1;

        for (var run = 0; run <= RetentionWorker.FailuresBeforeAlert; run++) await _worker.TickAsync(Ct);

        Assert.Equal([new RetentionFailedAlert(RetentionWorker.FailuresBeforeAlert)], _alerts.Sent);
    }

    [Fact]
    public async Task A_run_that_works_starts_the_count_over()
    {
        _retention.FailuresLeft = RetentionWorker.FailuresBeforeAlert - 1;
        for (var run = 0; run < RetentionWorker.FailuresBeforeAlert; run++) await _worker.TickAsync(Ct);

        _retention.FailuresLeft = RetentionWorker.FailuresBeforeAlert - 1;
        _clock.Advance(RetentionWorker.RunInterval);
        for (var run = 0; run < RetentionWorker.FailuresBeforeAlert - 1; run++) await _worker.TickAsync(Ct);

        Assert.Empty(_alerts.Sent);
    }

    [Fact]
    public async Task Stopping_the_worker_is_not_a_failure()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        _retention.ThrowCancellation = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _worker.TickAsync(stopped.Token));
        Assert.Empty(_logger.Entries);
    }

    private sealed class ScriptedRetention : IArticleRetention
    {
        public int FailuresLeft { get; set; }

        public bool ThrowCancellation { get; set; }

        public int Runs { get; private set; }

        public Task<RetentionRunResult> RunAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (ThrowCancellation) throw new OperationCanceledException(cancellationToken);
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("Database unreachable.");
            }

            return Task.FromResult(new RetentionRunResult(0, 0));
        }
    }
}
