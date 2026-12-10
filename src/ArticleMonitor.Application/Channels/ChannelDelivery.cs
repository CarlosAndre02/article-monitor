using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Search;
using ArticleMonitor.Domain.Channels;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.Application.Channels;

public enum ChannelUpdateResult
{
    Updated,

    /// <summary>The keyword has no channel, or was removed.</summary>
    NotFound,

    /// <summary>
    /// The keyword is linked to another channel now, the delivery was already recorded or is not due, or the
    /// channel changed meanwhile: nothing was saved.
    /// </summary>
    Conflict,
}

/// <param name="Keyword">The keyword's text, as registered.</param>
/// <param name="Items">The digest's most relevant first; the new ones oldest first.</param>
/// <param name="ThroughArticleId">What to acknowledge once the items are sent.</param>
public sealed record PendingDelivery(
    int KeywordId,
    string Keyword,
    ulong ChannelId,
    decimal MinRelevance,
    DeliveryKind Kind,
    IReadOnlyList<RelevantArticle> Items,
    long ThroughArticleId);

/// <summary>
/// What the channels are due, and the record of what was sent. Whoever sends acknowledges after sending: a send whose
/// acknowledgement is lost is sent again, which beats an article never sent.
/// </summary>
public sealed partial class ChannelDelivery(
    IKeywordChannelRepository channels,
    IRelevantArticleQueries articles,
    TimeProvider clock,
    ILogger<ChannelDelivery> logger)
{
    public const int DigestSize = 10;
    public const int BatchSize = 10;

    /// <summary>
    /// One delivery per channel with something due. A digest is listed even when empty, so that acknowledging it
    /// lets the new articles flow.
    /// </summary>
    public async Task<IReadOnlyList<PendingDelivery>> ListDueAsync(CancellationToken cancellationToken)
    {
        var due = new List<PendingDelivery>();
        foreach (var active in await channels.ListActiveAsync(cancellationToken))
        {
            var delivery = await DeliveryOfAsync(active, cancellationToken);
            if (delivery is not null) due.Add(delivery);
        }

        return due;
    }

    /// <summary>Records what was sent to <paramref name="channelId"/>.</summary>
    /// <param name="throughArticleId">For <see cref="DeliveryKind.New"/>, the last article sent.</param>
    public async Task<ChannelUpdateResult> AcknowledgeAsync(
        int keywordId,
        ulong channelId,
        DeliveryKind kind,
        long throughArticleId,
        CancellationToken cancellationToken)
    {
        var channel = await channels.FindAsync(keywordId, cancellationToken);
        if (channel is null) return ChannelUpdateResult.NotFound;
        if (channel.ChannelId != channelId) return ChannelUpdateResult.Conflict;

        var recorded = kind == DeliveryKind.Digest
            ? channel.TryCompleteDigest(clock.GetUtcNow())
            : channel.TryAdvanceDelivery(throughArticleId);
        if (!recorded) return ChannelUpdateResult.Conflict;

        return await SaveAsync(channel, cancellationToken);
    }

    /// <summary>Stops sending to <paramref name="channelId"/> until the keyword is linked again.</summary>
    public async Task<ChannelUpdateResult> PauseAsync(
        int keywordId, ulong channelId, ChannelPauseReason reason, CancellationToken cancellationToken)
    {
        var channel = await channels.FindAsync(keywordId, cancellationToken);
        if (channel is null) return ChannelUpdateResult.NotFound;
        if (channel.ChannelId != channelId) return ChannelUpdateResult.Conflict;

        channel.Pause(reason, clock.GetUtcNow());
        var result = await SaveAsync(channel, cancellationToken);
        if (result == ChannelUpdateResult.Updated) LogPaused(logger, keywordId, channelId, reason);
        return result;
    }

    private async Task<PendingDelivery?> DeliveryOfAsync(ActiveChannel active, CancellationToken cancellationToken)
    {
        var channel = active.Channel;
        switch (channel.Due(active.ScoredThroughArticleId))
        {
            case DeliveryKind.Digest:
                var digest = await articles.ListMostRelevantAsync(
                    channel.KeywordId, channel.MinRelevance, channel.StartArticleId, DigestSize, cancellationToken);
                return Delivery(active, DeliveryKind.Digest, digest, channel.StartArticleId);

            case DeliveryKind.New:
                var fresh = await articles.ListAfterAsync(
                    channel.KeywordId,
                    channel.MinRelevance,
                    channel.DeliveredThroughArticleId,
                    BatchSize,
                    cancellationToken);
                return fresh.Count == 0 ? null : Delivery(active, DeliveryKind.New, fresh, fresh[^1].ArticleId);

            default:
                return null;
        }
    }

    private static PendingDelivery Delivery(
        ActiveChannel active, DeliveryKind kind, IReadOnlyList<RelevantArticle> items, long throughArticleId) =>
        new(
            active.Channel.KeywordId,
            active.Keyword,
            active.Channel.ChannelId,
            active.Channel.MinRelevance,
            kind,
            items,
            throughArticleId);

    private async Task<ChannelUpdateResult> SaveAsync(KeywordChannel channel, CancellationToken cancellationToken) =>
        await channels.TrySaveAsync(channel, cancellationToken) == SaveKeywordResult.Saved
            ? ChannelUpdateResult.Updated
            : ChannelUpdateResult.Conflict;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Keyword {KeywordId}: channel {ChannelId} paused, {Reason}. Link the keyword again to resume")]
    private static partial void LogPaused(ILogger logger, int keywordId, ulong channelId, ChannelPauseReason reason);
}
