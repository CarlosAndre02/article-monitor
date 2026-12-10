using ArticleMonitor.Domain.Channels;

namespace ArticleMonitor.Application.Channels;

/// <summary>Where a keyword's articles are sent; <see cref="PausedAt"/> is set when sending stopped.</summary>
public sealed record KeywordChannelSummary(
    ulong ChannelId,
    decimal MinRelevance,
    DateTimeOffset LinkedAt,
    DateTimeOffset? PausedAt,
    ChannelPauseReason? PauseReason)
{
    public static KeywordChannelSummary Of(KeywordChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return new(channel.ChannelId, channel.MinRelevance, channel.LinkedAt, channel.PausedAt, channel.PauseReason);
    }
}
