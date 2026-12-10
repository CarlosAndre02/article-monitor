namespace ArticleMonitor.Domain.Channels;

public enum ChannelPauseReason
{
    /// <summary>The channel was deleted, or the bot can no longer see it.</summary>
    ChannelNotFound,

    /// <summary>The bot cannot send messages or embeds there, or the thread is locked.</summary>
    NoPermission,
}
