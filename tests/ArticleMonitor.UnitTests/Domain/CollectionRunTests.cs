using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Collection;

namespace ArticleMonitor.UnitTests.Domain;

public class CollectionRunTests
{
    private static readonly DateTimeOffset StartedAt = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FinishedAt = StartedAt.AddMinutes(3);
    private static readonly DegradedContentRule ContentRule = new(minArticles: 5, maxRate: 0.2);

    [Fact]
    public void Starts_running()
    {
        var run = CollectionRun.Start(sourceId: 1, RunTrigger.CatchUp, StartedAt);

        Assert.Equal(RunStatus.Running, run.Status);
        Assert.Equal(RunTrigger.CatchUp, run.Trigger);
        Assert.Null(run.FinishedAt);
    }

    [Fact]
    public void Has_a_duration_only_once_closed()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        Assert.Null(run.Duration);

        run.Interrupt(FinishedAt);

        Assert.Equal(TimeSpan.FromMinutes(3), run.Duration);
    }

    [Fact]
    public void Succeeds_without_failures()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        run.RecordDiscovered();
        run.RecordAdded(ContentStatus.Full);

        run.Finish(StopReason.ReachedKnownItems, possibleGap: false, ContentRule, FinishedAt);

        Assert.Equal(RunStatus.Succeeded, run.Status);
        Assert.Equal(StopReason.ReachedKnownItems, run.StopReason);
        Assert.Equal(FinishedAt, run.FinishedAt);
        Assert.Null(run.Errors);
    }

    [Fact]
    public void Partially_succeeds_when_something_was_discovered_despite_failures()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        run.RecordDiscovered();
        run.RecordFailure("Feed Política: HTTP 503");

        run.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, FinishedAt);

        Assert.Equal(RunStatus.PartiallySucceeded, run.Status);
        Assert.Contains("HTTP 503", run.Errors, StringComparison.Ordinal);
    }

    [Fact]
    public void Fails_when_nothing_could_be_discovered()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        run.RecordFailure("Feed Política: timeout");

        run.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, FinishedAt);

        Assert.Equal(RunStatus.Failed, run.Status);
    }

    [Fact]
    public void Abort_fails_the_run_with_the_error()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);

        run.Abort("Unexpected error", FinishedAt);

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Equal(1, run.Failures);
        Assert.Equal("Unexpected error", run.Errors);
    }

    [Fact]
    public void Counts_articles_stored_without_text()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        run.RecordAdded(ContentStatus.Full);
        run.RecordAdded(ContentStatus.LeadOnly);

        Assert.Equal(2, run.Added);
        Assert.Equal(1, run.LeadOnly);
    }

    [Theory]
    [InlineData(10, 0, 0, false)]
    [InlineData(10, 2, 0, false)]
    [InlineData(10, 3, 0, true)]
    [InlineData(10, 0, 3, true)]
    [InlineData(10, 2, 1, true)]
    [InlineData(4, 4, 0, false)]
    [InlineData(5, 5, 0, true)]
    public void Content_is_degraded_above_the_rate_with_enough_articles(
        int added, int fallbacks, int leadOnly, bool expected)
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        for (var i = 0; i < added - leadOnly; i++) run.RecordAdded(ContentStatus.Full);
        for (var i = 0; i < leadOnly; i++) run.RecordAdded(ContentStatus.LeadOnly);
        for (var i = 0; i < fallbacks; i++) run.RecordExtractionFallback();

        run.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, FinishedAt);

        Assert.Equal(expected, run.DegradedContent);
        Assert.Equal(expected, run.NeedsAttention);
    }

    [Fact]
    public void An_aborted_or_interrupted_run_has_no_content_verdict()
    {
        var aborted = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        var interrupted = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        foreach (var run in new[] { aborted, interrupted })
        {
            for (var i = 0; i < 10; i++) run.RecordAdded(ContentStatus.LeadOnly);
        }

        aborted.Abort("Unexpected error", FinishedAt);
        interrupted.Interrupt(FinishedAt);

        Assert.False(aborted.DegradedContent);
        Assert.False(interrupted.DegradedContent);
    }

    [Theory]
    [InlineData(RunStatus.Succeeded, false, false)]
    [InlineData(RunStatus.Succeeded, true, true)]
    [InlineData(RunStatus.PartiallySucceeded, false, false)]
    [InlineData(RunStatus.Failed, false, true)]
    public void Needs_attention_when_it_failed_or_may_have_missed_articles(
        RunStatus status, bool possibleGap, bool expected)
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        if (status != RunStatus.Failed) run.RecordDiscovered();
        if (status != RunStatus.Succeeded) run.RecordFailure("Feed Política: HTTP 503");

        run.Finish(StopReason.EndOfSource, possibleGap, ContentRule, FinishedAt);

        Assert.Equal(status, run.Status);
        Assert.Equal(expected, run.NeedsAttention);
    }

    [Fact]
    public void An_interrupted_run_needs_no_attention()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);

        run.Interrupt(FinishedAt);

        Assert.False(run.NeedsAttention);
    }

    [Theory]
    [InlineData(0, 0.2)]
    [InlineData(-1, 0.2)]
    [InlineData(5, 0)]
    [InlineData(5, 1.01)]
    [InlineData(5, double.NaN)]
    public void A_content_rule_needs_articles_and_a_rate_up_to_one(int minArticles, double maxRate) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new DegradedContentRule(minArticles, maxRate));

    [Fact]
    public void Truncates_long_error_digests()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        for (var i = 0; i < 200; i++) run.RecordFailure($"https://g1.globo.com/artigo-{i}.ghtml: HTTP 500");

        run.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, FinishedAt);

        Assert.Equal(CollectionRun.ErrorsMaxLength, run.Errors!.Length);
    }

    [Fact]
    public void Cannot_be_closed_twice()
    {
        var run = CollectionRun.Start(1, RunTrigger.Scheduled, StartedAt);
        run.Interrupt(FinishedAt);

        Assert.Throws<InvalidOperationException>(
            () => run.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, FinishedAt));
    }
}
