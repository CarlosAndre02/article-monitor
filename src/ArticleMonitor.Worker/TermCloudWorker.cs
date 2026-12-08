using ArticleMonitor.Application.Keywords;

namespace ArticleMonitor.Worker;

/// <summary>
/// Generates the term clouds of pending keywords. Checks every few seconds, so a keyword registered or requested
/// again through the API starts right away. Runs apart from the collection, which a slow LLM must not delay.
/// </summary>
public sealed partial class TermCloudWorker(
    ITermCloudGeneration generation,
    TimeProvider clock,
    ILogger<TermCloudWorker> logger) : BackgroundService
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(15);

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
        try
        {
            await generation.RunDueAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Usually the database is not reachable yet (e.g. right after boot): retried at the next check.
            LogGenerationFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Term cloud generation failed; retrying at the next check")]
    private static partial void LogGenerationFailed(ILogger logger, Exception exception);
}
