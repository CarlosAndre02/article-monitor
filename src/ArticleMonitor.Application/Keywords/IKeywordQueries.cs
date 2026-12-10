using ArticleMonitor.Application.Channels;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Application.Keywords;

/// <summary>Read side of the keywords.</summary>
public interface IKeywordQueries
{
    /// <summary>
    /// Up to <paramref name="limit"/> keywords in registration order, starting after <paramref name="afterId"/>; only
    /// the ones whose comparison key starts with <paramref name="keyPrefix"/>, when given.
    /// </summary>
    /// <param name="keyPrefix">Already folded, as by <see cref="KeywordText.FoldForSearch"/>.</param>
    Task<KeywordPage> ListAsync(int? afterId, int limit, string? keyPrefix, CancellationToken cancellationToken);

    /// <summary>The keyword with its term cloud, or null when it does not exist.</summary>
    Task<KeywordDetails?> FindAsync(int id, CancellationToken cancellationToken);
}

/// <param name="Channel">Where its articles are sent; null when nowhere.</param>
public sealed record KeywordSummary(
    int Id,
    string Text,
    string? Description,
    KeywordStatus Status,
    DateTimeOffset RegisteredAt,
    KeywordChannelSummary? Channel = null)
{
    public static KeywordSummary Of(Keyword keyword, KeywordChannelSummary? channel = null)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        return new(keyword.Id, keyword.Text, keyword.Description, keyword.Status, keyword.RegisteredAt, channel);
    }
}

/// <summary>A keyword with its term cloud, empty until the keyword is ready.</summary>
public sealed record KeywordDetails(
    KeywordSummary Keyword,
    IReadOnlyList<KeywordTerm> Terms,
    int GenerationAttempts,
    GenerationFailure? FailureReason,
    string? CloudModel,
    DateTimeOffset? CloudGeneratedAt);

/// <summary>A page of keywords. <see cref="NextAfterId"/> is null on the last page.</summary>
public sealed record KeywordPage(IReadOnlyList<KeywordSummary> Items, int? NextAfterId);
