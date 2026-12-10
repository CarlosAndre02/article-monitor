namespace ArticleMonitor.Contracts.Channels;

/// <summary>The API's sizes for a channel's deliveries, for a client to tell. A unit test keeps them equal.</summary>
public static class ChannelLimits
{
    /// <summary>How many articles the digest sent when a channel is linked holds, at most.</summary>
    public const int DigestSize = 10;
}
