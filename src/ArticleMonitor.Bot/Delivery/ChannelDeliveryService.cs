using Discord;
using Discord.WebSocket;

namespace ArticleMonitor.Bot.Delivery;

/// <summary>
/// Sends each linked channel its articles, asking the API every minute. The scores come in batches after each
/// collection, so a minute is soon enough, and a pass with nothing due costs one request.
/// </summary>
internal sealed partial class ChannelDeliveryService(
    DiscordSocketClient client,
    IServiceScopeFactory scopes,
    ILogger<ChannelDeliveryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            // Disconnected, the sends would fail and leave the channels for the next pass anyway.
            if (client.ConnectionState != ConnectionState.Connected) continue;

            // A pass that fails must not stop the next ones.
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ChannelDeliveryRun>().RunAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogPassFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The delivery to the channels failed; trying again in a minute")]
    private static partial void LogPassFailed(ILogger logger, Exception exception);
}
