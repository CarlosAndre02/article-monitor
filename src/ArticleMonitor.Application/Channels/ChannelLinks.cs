using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Channels;

public abstract record LinkResult
{
    private LinkResult()
    {
    }

    public sealed record Linked(KeywordChannelSummary Channel) : LinkResult;

    public sealed record KeywordNotFound : LinkResult;

    /// <summary>The keyword's channel changed meanwhile: nothing was saved.</summary>
    public sealed record Conflict : LinkResult;
}

/// <summary>Links a keyword to the channel its relevant articles are sent to, and unlinks it.</summary>
public sealed partial class ChannelLinks(
    IKeywordChannelRepository channels,
    IOptions<ChannelOptions> options,
    TimeProvider clock,
    ILogger<ChannelLinks> logger)
{
    /// <summary>
    /// Links the keyword to <paramref name="channelId"/>, or links it again: see <see cref="KeywordChannel.Relink"/>.
    /// </summary>
    /// <param name="minRelevance">From 0 to 1; the configured default when null.</param>
    public async Task<LinkResult> LinkAsync(
        int keywordId, ulong channelId, decimal? minRelevance, CancellationToken cancellationToken)
    {
        if (minRelevance is { } min && !KeywordChannel.IsValidMinRelevance(min))
            throw new ArgumentOutOfRangeException(nameof(minRelevance), minRelevance, "Use 0 to 1.");

        var threshold = minRelevance ?? options.Value.DefaultMinRelevance;
        var newestArticleId = await channels.NewestArticleIdAsync(cancellationToken);
        var now = clock.GetUtcNow();

        var channel = await channels.FindAsync(keywordId, cancellationToken);
        if (channel is null)
        {
            channel = KeywordChannel.Link(keywordId, channelId, threshold, newestArticleId, now);
            var added = await channels.TryAddAsync(channel, cancellationToken);
            if (added == AddChannelResult.KeywordNotFound) return new LinkResult.KeywordNotFound();
            if (added == AddChannelResult.Duplicate) return new LinkResult.Conflict();
        }
        else
        {
            channel.Relink(channelId, threshold, newestArticleId, now);
            if (await channels.TrySaveAsync(channel, cancellationToken) == SaveKeywordResult.Stale)
                return new LinkResult.Conflict();
        }

        LogLinked(logger, keywordId, channelId, threshold);
        return new LinkResult.Linked(KeywordChannelSummary.Of(channel));
    }

    /// <summary>Stops sending the keyword's articles. False when it has no channel.</summary>
    public async Task<bool> UnlinkAsync(int keywordId, CancellationToken cancellationToken)
    {
        if (!await channels.RemoveAsync(keywordId, cancellationToken)) return false;

        LogUnlinked(logger, keywordId);
        return true;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Keyword {KeywordId} linked to channel {ChannelId} from relevance {MinRelevance}")]
    private static partial void LogLinked(ILogger logger, int keywordId, ulong channelId, decimal minRelevance);

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId} unlinked from its channel")]
    private static partial void LogUnlinked(ILogger logger, int keywordId);
}
