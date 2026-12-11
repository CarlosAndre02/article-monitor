using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.UnitTests.Application;
using ArticleMonitor.Worker;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Worker;

public class EmbeddingWorkerTests
{
    private readonly ScriptedGeneration _generation = new();
    private readonly RecordingLogger<EmbeddingWorker> _logger = new();
    private readonly RecordingOpsAlerts _alerts = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task While_the_model_answers_it_checks_every_few_seconds()
    {
        var worker = Worker();

        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
        Assert.Empty(_logger.Entries);
    }

    [Fact]
    public async Task Each_failure_in_a_row_doubles_the_wait_up_to_a_limit()
    {
        _generation.Results.Enqueue(Enumerable.Repeat(EmbeddingRunResult.Failed, 7));
        var worker = Worker();

        var waits = new List<TimeSpan>();
        for (var run = 0; run < 7; run++) waits.Add(await worker.TickAsync(Ct));

        Assert.Equal(
            [
                TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4),
                TimeSpan.FromMinutes(8), EmbeddingWorker.MaxWait, EmbeddingWorker.MaxWait,
            ],
            waits);
    }

    [Fact]
    public async Task A_stall_long_enough_to_need_someone_is_logged_as_an_error()
    {
        _generation.Results.Enqueue(Enumerable.Repeat(EmbeddingRunResult.Failed, EmbeddingWorker.FailuresBeforeError));
        var worker = Worker();

        for (var run = 0; run < EmbeddingWorker.FailuresBeforeError; run++) await worker.TickAsync(Ct);

        Assert.Equal(
            [.. Enumerable.Repeat(LogLevel.Information, EmbeddingWorker.FailuresBeforeError - 1), LogLevel.Error],
            _logger.Entries.Select(entry => entry.Level));
        Assert.StartsWith("Embedding failed 5 times in a row, so new articles", _logger.Entries[^1].Message);
    }

    [Fact]
    public async Task A_run_that_works_again_goes_back_to_the_normal_interval()
    {
        _generation.Results.Enqueue([EmbeddingRunResult.Failed, EmbeddingRunResult.Failed]);
        var worker = Worker();
        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
        Assert.Equal("Embedding works again after 2 failed runs", _logger.Entries[^1].Message);
        Assert.Empty(_alerts.Sent);

        _generation.Results.Enqueue([EmbeddingRunResult.Failed]);
        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
    }

    [Fact]
    public async Task A_stall_raises_one_alert_and_its_end_another()
    {
        const int failures = EmbeddingWorker.FailuresBeforeError + 2;
        _generation.Results.Enqueue(Enumerable.Repeat(EmbeddingRunResult.Failed, failures));
        var worker = Worker();

        for (var run = 0; run < failures; run++) await worker.TickAsync(Ct);

        Assert.Equal([new EmbeddingStalledAlert(EmbeddingWorker.FailuresBeforeError)], _alerts.Sent);

        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(
            [new EmbeddingStalledAlert(EmbeddingWorker.FailuresBeforeError), new EmbeddingRecoveredAlert(failures)],
            _alerts.Sent);
    }

    [Fact]
    public async Task An_unexpected_error_counts_as_a_failure_and_never_stops_the_worker()
    {
        _generation.ThrowNext = true;
        var worker = Worker();

        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
        Assert.Contains(_logger.Entries, entry => entry.Level == LogLevel.Error
            && entry.Message == "Embedding failed unexpectedly");

        Assert.Equal(EmbeddingWorker.CheckInterval, await worker.TickAsync(Ct));
        Assert.Equal(2, _generation.Runs);
    }

    [Fact]
    public async Task Stopping_the_worker_is_not_a_failure()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        _generation.ThrowCancellation = true;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Worker().TickAsync(stopped.Token));
        Assert.Empty(_logger.Entries);
    }

    private EmbeddingWorker Worker() => new(_generation, new FakeTimeProvider(), _alerts, _logger);

    private sealed class ScriptedGeneration : IEmbeddingGeneration
    {
        /// <summary>The next results; completed once empty.</summary>
        public Queue<EmbeddingRunResult> Results { get; } = new();

        public bool ThrowNext { get; set; }

        public bool ThrowCancellation { get; set; }

        public int Runs { get; private set; }

        public Task<EmbeddingRunResult> RunAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (ThrowCancellation) throw new OperationCanceledException(cancellationToken);
            if (ThrowNext)
            {
                ThrowNext = false;
                throw new InvalidOperationException("Database unreachable.");
            }

            return Task.FromResult(Results.TryDequeue(out var result) ? result : EmbeddingRunResult.Completed);
        }
    }
}

internal static class QueueExtensions
{
    public static void Enqueue<T>(this Queue<T> queue, IEnumerable<T> items)
    {
        foreach (var item in items) queue.Enqueue(item);
    }
}
