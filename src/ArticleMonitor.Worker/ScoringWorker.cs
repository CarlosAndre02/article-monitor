using ArticleMonitor.Application.Scoring;

namespace ArticleMonitor.Worker;

/// <summary>
/// Scores the articles for the ready keywords. Checks every few seconds, so new articles and a keyword whose cloud
/// was just generated are scored soon. Runs apart from the collection and the cloud generation, which it never delays.
/// </summary>
public sealed partial class ScoringWorker(
    ILexicalScoring scoring,
    TimeProvider clock,
    ILogger<ScoringWorker> logger) : BackgroundService
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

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
            await scoring.RunAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Usually the database is not reachable yet (e.g. right after boot): retried at the next check.
            LogScoringFailed(logger, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Lexical scoring failed; retrying at the next check")]
    private static partial void LogScoringFailed(ILogger logger, Exception exception);
}
