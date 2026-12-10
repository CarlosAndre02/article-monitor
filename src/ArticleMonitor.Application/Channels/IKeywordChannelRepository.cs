using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Channels;

namespace ArticleMonitor.Application.Channels;

public enum AddChannelResult
{
    Added,
    KeywordNotFound,

    /// <summary>Another request linked the keyword first.</summary>
    Duplicate,
}

public interface IKeywordChannelRepository
{
    /// <summary>The tracked channel of the keyword, or null when it has none.</summary>
    Task<KeywordChannel?> FindAsync(int keywordId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the channel right away; the keyword's foreign key turns a removed keyword into a result.
    /// </summary>
    Task<AddChannelResult> TryAddAsync(KeywordChannel channel, CancellationToken cancellationToken);

    /// <summary>Saves the changes of a tracked channel, unless it changed in the database since it was read.</summary>
    Task<SaveKeywordResult> TrySaveAsync(KeywordChannel channel, CancellationToken cancellationToken);

    /// <summary>False when the keyword has no channel.</summary>
    Task<bool> RemoveAsync(int keywordId, CancellationToken cancellationToken);

    /// <summary>The newest article stored, or 0: where a new channel starts.</summary>
    Task<long> NewestArticleIdAsync(CancellationToken cancellationToken);

    /// <summary>The channels not paused, with what their keyword's scoring has reached.</summary>
    Task<IReadOnlyList<ActiveChannel>> ListActiveAsync(CancellationToken cancellationToken);
}

/// <param name="Keyword">The keyword's text, as registered.</param>
/// <param name="ScoredThroughArticleId">The last article scored for the keyword.</param>
public sealed record ActiveChannel(KeywordChannel Channel, string Keyword, long ScoredThroughArticleId);
