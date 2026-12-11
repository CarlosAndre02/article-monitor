using ArticleMonitor.Application.Operations;

namespace ArticleMonitor.Infrastructure.Alerts;

/// <summary>No webhook configured: the alerts stay in the logs, which already record each event.</summary>
internal sealed class NoOpsAlerts : IOpsAlerts
{
    public Task SendAsync(OpsAlert alert, CancellationToken cancellationToken) => Task.CompletedTask;
}
