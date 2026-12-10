using ArticleMonitor.Contracts.Search;

namespace ArticleMonitor.Contracts.Channels;

/// <param name="ChannelId">The Discord channel or thread.</param>
/// <param name="MinRelevance">From 0 to 1; the API's default when null.</param>
public sealed record LinkChannelRequest(ulong ChannelId, decimal? MinRelevance);

/// <param name="PausedAt">When sending stopped; null while it goes on. Linking the keyword again resumes it.</param>
/// <param name="PauseReason"><c>ChannelNotFound</c> or <c>NoPermission</c>; null while it goes on.</param>
public sealed record KeywordChannelResponse(
    ulong ChannelId,
    decimal MinRelevance,
    DateTimeOffset LinkedAt,
    DateTimeOffset? PausedAt,
    string? PauseReason);

/// <param name="Keyword">The keyword's text, as registered.</param>
/// <param name="Kind">
/// <c>Digest</c>, once, the most relevant of the articles collected before the link (possibly none), most relevant
/// first; then <c>New</c>, the articles scored since the last delivery, oldest first.
/// </param>
/// <param name="ThroughArticleId">What to acknowledge once the items are sent.</param>
public sealed record ChannelDeliveryResponse(
    int KeywordId,
    string Keyword,
    ulong ChannelId,
    decimal MinRelevance,
    string Kind,
    IReadOnlyList<RelevantArticleResponse> Items,
    long ThroughArticleId);

/// <summary>Records a delivery as sent; an unacknowledged one is listed again.</summary>
/// <param name="ChannelId">The channel it was sent to: refused if the keyword was linked elsewhere meanwhile.</param>
public sealed record AcknowledgeDeliveryRequest(ulong ChannelId, string? Kind, long ThroughArticleId);

/// <param name="Reason"><c>ChannelNotFound</c> or <c>NoPermission</c>.</param>
public sealed record PauseChannelRequest(ulong ChannelId, string? Reason);
