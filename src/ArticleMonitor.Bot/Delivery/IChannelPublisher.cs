using ArticleMonitor.Bot.Presentation;

namespace ArticleMonitor.Bot.Delivery;

internal enum PublishOutcome
{
    Sent,

    /// <summary>The channel was deleted, or the bot can no longer see it.</summary>
    ChannelNotFound,

    /// <summary>The bot cannot send messages or embeds there, or the thread is locked.</summary>
    NoPermission,

    /// <summary>Anything else, e.g. Discord unavailable: worth trying again later.</summary>
    Failed,
}

/// <summary>Sends messages to a channel. Kept apart from Discord so the delivery can be tested without it.</summary>
internal interface IChannelPublisher
{
    /// <summary>Sends the messages in order, stopping at the first that fails.</summary>
    Task<PublishOutcome> PublishAsync(
        ulong channelId, IReadOnlyList<Reply> messages, CancellationToken cancellationToken);
}
