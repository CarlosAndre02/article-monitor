using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Worker;

public class ScoringWorkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_check_scores_what_is_pending()
    {
        var scoring = new CountingScoring();
        var worker = new ScoringWorker(scoring, new FakeTimeProvider(), NullLogger<ScoringWorker>.Instance);

        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(2, scoring.Runs);
    }

    [Fact]
    public async Task A_failed_check_is_retried_at_the_next_one()
    {
        var scoring = new CountingScoring { FailNext = true };
        var worker = new ScoringWorker(scoring, new FakeTimeProvider(), NullLogger<ScoringWorker>.Instance);

        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(2, scoring.Runs);
    }

    private sealed class CountingScoring : IRelevanceScoring
    {
        public bool FailNext { get; set; }

        public int Runs { get; private set; }

        public Task<int> RunAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (!FailNext) return Task.FromResult(0);

            FailNext = false;
            throw new InvalidOperationException("Database unreachable.");
        }
    }
}
