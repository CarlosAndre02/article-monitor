using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Worker;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Worker;

public class TermCloudWorkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_check_generates_the_due_clouds()
    {
        var generation = new CountingGeneration();
        var worker = new TermCloudWorker(generation, new FakeTimeProvider(), NullLogger<TermCloudWorker>.Instance);

        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(2, generation.Runs);
    }

    [Fact]
    public async Task A_failed_check_is_retried_at_the_next_one()
    {
        var generation = new CountingGeneration { FailNext = true };
        var worker = new TermCloudWorker(generation, new FakeTimeProvider(), NullLogger<TermCloudWorker>.Instance);

        await worker.TickAsync(Ct);
        await worker.TickAsync(Ct);

        Assert.Equal(2, generation.Runs);
    }

    private sealed class CountingGeneration : ITermCloudGeneration
    {
        public bool FailNext { get; set; }

        public int Runs { get; private set; }

        public Task<int> RunDueAsync(CancellationToken cancellationToken)
        {
            Runs++;
            if (!FailNext) return Task.FromResult(0);

            FailNext = false;
            throw new InvalidOperationException("Database unreachable.");
        }
    }
}
