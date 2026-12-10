namespace ArticleMonitor.Domain.Channels;

/// <summary>
/// The channel a keyword's relevant articles are sent to, at most one per keyword. Linking it marks the newest
/// article: the ones up to it are summed up once, in a digest of the most relevant, and the ones after it are sent as
/// they are scored. The scores of a keyword are stored in article order, so a cursor on the last article sent never
/// skips one; it never goes back, so an article is not sent twice when the keyword is scored again.
/// </summary>
public sealed class KeywordChannel
{
    public const decimal MinRelevanceFloor = 0m;
    public const decimal MinRelevanceCeiling = 1m;

    private KeywordChannel(
        int keywordId, ulong channelId, decimal minRelevance, long startArticleId, DateTimeOffset linkedAt)
    {
        KeywordId = keywordId;
        LinkedAt = linkedAt;
        Retarget(channelId, startArticleId);
        MinRelevance = minRelevance;
    }

    // Used by EF Core.
    private KeywordChannel()
    {
    }

    public int KeywordId { get; private set; }

    /// <summary>The Discord channel or thread.</summary>
    public ulong ChannelId { get; private set; }

    /// <summary>From 0 to 1: the articles below it are not sent.</summary>
    public decimal MinRelevance { get; private set; }

    /// <summary>The newest article when the channel was linked; 0 when there was none.</summary>
    public long StartArticleId { get; private set; }

    /// <summary>The last article sent after the digest; <see cref="StartArticleId"/> before the first.</summary>
    public long DeliveredThroughArticleId { get; private set; }

    /// <summary>Null until the digest is sent.</summary>
    public DateTimeOffset? DigestDeliveredAt { get; private set; }

    /// <summary>When sending stopped because the channel could not be reached; null while it is sent to.</summary>
    public DateTimeOffset? PausedAt { get; private set; }

    public ChannelPauseReason? PauseReason { get; private set; }

    public DateTimeOffset LinkedAt { get; private set; }

    /// <param name="newestArticleId">The newest article stored, or 0.</param>
    public static KeywordChannel Link(
        int keywordId, ulong channelId, decimal minRelevance, long newestArticleId, DateTimeOffset linkedAt)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(keywordId);
        EnsureValid(channelId, minRelevance, newestArticleId);
        return new KeywordChannel(keywordId, channelId, minRelevance, newestArticleId, linkedAt);
    }

    public static bool IsValidMinRelevance(decimal minRelevance) =>
        minRelevance is >= MinRelevanceFloor and <= MinRelevanceCeiling;

    /// <summary>
    /// Links the keyword again, which resumes a paused channel. A new channel starts over, digest included, since it
    /// holds nothing yet; the same one keeps what it was sent, so a new threshold does not send it again.
    /// </summary>
    public void Relink(ulong channelId, decimal minRelevance, long newestArticleId, DateTimeOffset linkedAt)
    {
        EnsureValid(channelId, minRelevance, newestArticleId);

        if (channelId != ChannelId)
        {
            Retarget(channelId, newestArticleId);
            LinkedAt = linkedAt;
        }

        MinRelevance = minRelevance;
        PausedAt = null;
        PauseReason = null;
    }

    /// <summary>
    /// What is due to be sent: nothing while paused; the digest once the keyword is scored through
    /// <see cref="StartArticleId"/>, so it covers every article it sums up; then the articles after the cursor.
    /// </summary>
    /// <param name="scoredThroughArticleId">The last article scored for the keyword.</param>
    public DeliveryKind? Due(long scoredThroughArticleId)
    {
        if (PausedAt is not null) return null;
        if (DigestDeliveredAt is not null) return DeliveryKind.New;

        return scoredThroughArticleId >= StartArticleId ? DeliveryKind.Digest : null;
    }

    /// <summary>Records the digest as sent. False when it already was.</summary>
    public bool TryCompleteDigest(DateTimeOffset deliveredAt)
    {
        if (DigestDeliveredAt is not null) return false;

        DigestDeliveredAt = deliveredAt;
        return true;
    }

    /// <summary>
    /// Records that the articles up to <paramref name="articleId"/> were sent. False before the digest, or for an
    /// article before the cursor, which never goes back; the same article again changes nothing.
    /// </summary>
    public bool TryAdvanceDelivery(long articleId)
    {
        if (DigestDeliveredAt is null || articleId < DeliveredThroughArticleId) return false;

        DeliveredThroughArticleId = articleId;
        return true;
    }

    /// <summary>Stops sending until the keyword is linked again.</summary>
    public void Pause(ChannelPauseReason reason, DateTimeOffset pausedAt)
    {
        PausedAt = pausedAt;
        PauseReason = reason;
    }

    private void Retarget(ulong channelId, long newestArticleId)
    {
        ChannelId = channelId;
        StartArticleId = newestArticleId;
        DeliveredThroughArticleId = newestArticleId;
        DigestDeliveredAt = null;
    }

    private static void EnsureValid(ulong channelId, decimal minRelevance, long newestArticleId)
    {
        if (channelId == 0) throw new ArgumentOutOfRangeException(nameof(channelId), "A channel id is never 0.");
        if (!IsValidMinRelevance(minRelevance))
            throw new ArgumentOutOfRangeException(nameof(minRelevance), minRelevance, "Use 0 to 1.");
        ArgumentOutOfRangeException.ThrowIfNegative(newestArticleId);
    }
}
