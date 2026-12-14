using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Sources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Collection;

/// <summary>
/// Runs one collection of a source and records it, whatever happens. A run that needs attention raises an alert.
/// </summary>
public sealed partial class CollectSource(
    SourceHarvester harvester,
    ICollectionRunRepository runs,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IOptions<CollectionOptions> options,
    IOpsAlerts alerts,
    ILogger<CollectSource> logger)
{
    public async Task<CollectionRun> ExecuteAsync(
        Source source, ISourceModule module, RunTrigger trigger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(module);

        var run = CollectionRun.Start(source.Id, trigger, clock.GetUtcNow());
        runs.Add(run);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Every log written during the run, by any class, carries the source and the run.
        using (RunScope(logger, source.Key.Value, run.Id))
        {
            await CollectAsync(source, module, run, cancellationToken);
        }

        return run;
    }

    private async Task CollectAsync(
        Source source, ISourceModule module, CollectionRun run, CancellationToken cancellationToken)
    {
        try
        {
            var harvest = await harvester.HarvestAsync(new HarvestScope(source, module, run), cancellationToken);
            Complete(source, run, harvest);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            run.Interrupt(clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            // An unexpected failure of one source must not stop the others.
            LogRunAborted(logger, exception, source.Key.Value);
            run.Abort($"Unexpected {exception.GetType().Name}: {exception.Message}", clock.GetUtcNow());
            source.RecordFailedRun(run.StartedAt);
        }

        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        LogRunFinished(
            logger,
            source.Key.Value,
            run.Status,
            run.StopReason,
            run.Added,
            run.Duplicates,
            run.Failures,
            run.Duration);
        if (run.DegradedContent)
            LogContentDegraded(logger, source.Key.Value, run.ExtractionFallbacks, run.LeadOnly, run.Added);

        // Sent once the run is saved, so the alert never points to a run that is not there.
        if (run.NeedsAttention) await alerts.SendAsync(CollectionRunAlert.Of(source.Key.Value, run), cancellationToken);
    }

    private void Complete(Source source, CollectionRun run, HarvestResult harvest)
    {
        run.Finish(
            harvest.Outcome.StopReason, harvest.Outcome.PossibleGap, options.Value.ContentRule(), clock.GetUtcNow());
        if (run.Status == RunStatus.Failed)
        {
            source.RecordFailedRun(run.StartedAt);
            return;
        }

        source.CompleteRun(run.StartedAt, harvest.NewestPublishedAt, harvest.DiscoveryState);
    }

    private static readonly Func<ILogger, string, long, IDisposable?> RunScope =
        LoggerMessage.DefineScope<string, long>("Collection of {Source}, run {RunId}");

    [LoggerMessage(Level = LogLevel.Error, Message = "Collection of {Source} aborted by an unexpected error")]
    private static partial void LogRunAborted(ILogger logger, Exception exception, string source);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Content of {Source} looks degraded: {Fallbacks} fallbacks and {LeadOnly} lead-only in {Added} "
            + "new articles. The site may have changed its layout or be blocking requests")]
    private static partial void LogContentDegraded(
        ILogger logger, string source, int fallbacks, int leadOnly, int added);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Collection of {Source} finished as {Status} ({StopReason}): {Added} added, "
            + "{Duplicates} duplicates, {Failures} failures, in {Elapsed}")]
    private static partial void LogRunFinished(
        ILogger logger,
        string source,
        RunStatus status,
        StopReason? stopReason,
        int added,
        int duplicates,
        int failures,
        TimeSpan? elapsed);
}
