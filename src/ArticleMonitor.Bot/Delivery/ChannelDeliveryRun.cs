using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Channels;

namespace ArticleMonitor.Bot.Delivery;

/// <summary>
/// One pass: sends each channel what the API says it is due, then acknowledges it. A delivery not acknowledged (the
/// API or Discord failed) is listed again on the next pass, so an article may arrive twice but is never lost. A
/// channel that cannot be reached is paused, rather than retried forever.
/// </summary>
internal sealed partial class ChannelDeliveryRun(
    ArticleMonitorApiClient api,
    IChannelPublisher publisher,
    ILogger<ChannelDeliveryRun> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        // Unavailable is logged by the client; the next pass tries again.
        if (await api.ListDeliveriesAsync(cancellationToken) is not ApiResult<ChannelDeliveryResponse[]>.Ok due) return;

        foreach (var delivery in due.Value) await DeliverAsync(delivery, cancellationToken);
    }

    private async Task DeliverAsync(ChannelDeliveryResponse delivery, CancellationToken cancellationToken)
    {
        // An empty digest is acknowledged without a message, so the new articles start flowing.
        var messages = DeliveryFormatter.Messages(delivery);
        var outcome = messages.Count == 0
            ? PublishOutcome.Sent
            : await publisher.PublishAsync(delivery.ChannelId, messages, cancellationToken);

        switch (outcome)
        {
            case PublishOutcome.Sent:
                var acknowledged = await api.AcknowledgeDeliveryAsync(delivery, cancellationToken);
                if (acknowledged is ApiResult<Done>.Ok)
                    LogDelivered(logger, delivery.Items.Count, delivery.KeywordId, delivery.ChannelId, delivery.Kind);
                else
                    LogNotAcknowledged(logger, delivery.KeywordId, delivery.ChannelId);
                break;

            case PublishOutcome.ChannelNotFound or PublishOutcome.NoPermission:
                await api.PauseChannelAsync(
                    delivery.KeywordId, delivery.ChannelId, outcome.ToString(), cancellationToken);
                break;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "{Count} articles of keyword {KeywordId} sent to channel {ChannelId} ({Kind})")]
    private static partial void LogDelivered(ILogger logger, int count, int keywordId, ulong channelId, string kind);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Articles of keyword {KeywordId} sent to channel {ChannelId} but not acknowledged: sent again later")]
    private static partial void LogNotAcknowledged(ILogger logger, int keywordId, ulong channelId);
}
