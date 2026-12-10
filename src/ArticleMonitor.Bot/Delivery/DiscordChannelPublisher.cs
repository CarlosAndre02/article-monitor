using ArticleMonitor.Bot.Presentation;
using Discord;
using Discord.Net;
using Discord.WebSocket;

namespace ArticleMonitor.Bot.Delivery;

internal sealed partial class DiscordChannelPublisher(
    DiscordSocketClient client, ILogger<DiscordChannelPublisher> logger) : IChannelPublisher
{
    public async Task<PublishOutcome> PublishAsync(
        ulong channelId, IReadOnlyList<Reply> messages, CancellationToken cancellationToken)
    {
        var options = new RequestOptions { CancelToken = cancellationToken };
        try
        {
            // From the cache, or from Discord: a thread archived meanwhile is no longer cached.
            if (await client.GetChannelAsync(channelId, options) is not IMessageChannel channel)
                return PublishOutcome.ChannelNotFound;

            foreach (var message in messages)
            {
                await channel.SendMessageAsync(
                    message.Text, embeds: [.. message.Embeds], allowedMentions: AllowedMentions.None, options: options);
            }

            return PublishOutcome.Sent;
        }
        catch (HttpException exception) when (OutcomeOf(exception.DiscordCode) is { } outcome)
        {
            LogRefused(logger, channelId, exception.DiscordCode, exception.Reason);
            return outcome;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, exception, channelId);
            return PublishOutcome.Failed;
        }
    }

    /// <summary>The refusals that last until someone changes the channel; null for the others.</summary>
    public static PublishOutcome? OutcomeOf(DiscordErrorCode? code) => code switch
    {
        DiscordErrorCode.UnknownChannel => PublishOutcome.ChannelNotFound,
        DiscordErrorCode.MissingPermissions
            or DiscordErrorCode.InsufficientPermissions
            or DiscordErrorCode.CannotExecuteOnArchivedThread => PublishOutcome.NoPermission,
        _ => null,
    };

    [LoggerMessage(
        Level = LogLevel.Warning, Message = "Channel {ChannelId} refused the articles: {DiscordCode} {Reason}")]
    private static partial void LogRefused(
        ILogger logger, ulong channelId, DiscordErrorCode? discordCode, string? reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Articles not sent to channel {ChannelId}; trying again later")]
    private static partial void LogFailed(ILogger logger, Exception exception, ulong channelId);
}
