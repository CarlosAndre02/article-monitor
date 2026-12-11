namespace ArticleMonitor.Application.Operations;

/// <summary>Where the alerts go: a channel someone watches, or nowhere when none is configured.</summary>
public interface IOpsAlerts
{
    /// <summary>
    /// Sends the alert. Never throws, not even when cancelled: a failed alert is logged, and the work that raised it
    /// goes on.
    /// </summary>
    Task SendAsync(OpsAlert alert, CancellationToken cancellationToken);
}
