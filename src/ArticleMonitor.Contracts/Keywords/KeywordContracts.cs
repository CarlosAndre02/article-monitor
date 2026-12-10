using ArticleMonitor.Contracts.Channels;

namespace ArticleMonitor.Contracts.Keywords;

// What the API's clients see. Kept apart from the domain types, so a client depends on these records only.

public sealed record RegisterKeywordRequest(string? Text, string? Description);

/// <param name="Status">
/// <c>Pending</c> until the keyword's term cloud is generated, then <c>Ready</c>; <c>Failed</c> after every
/// attempt failed.
/// </param>
/// <param name="Channel">Where its relevant articles are sent; null when nowhere.</param>
public sealed record KeywordResponse(
    int Id,
    string Text,
    string? Description,
    string Status,
    DateTimeOffset RegisteredAt,
    KeywordChannelResponse? Channel = null);

/// <param name="Status">Same as in <see cref="KeywordResponse"/>.</param>
/// <param name="Terms">The term cloud; empty until the keyword is <c>Ready</c>.</param>
/// <param name="GenerationAttempts">Attempts begun so far; on a ready keyword, the attempts it took.</param>
/// <param name="FailureReason">
/// Why the last attempt failed: <c>InvalidResponse</c>, <c>ProviderUnavailable</c>, <c>Timeout</c> or
/// <c>Unexpected</c>.
/// </param>
/// <param name="CloudModel">Provider and model that generated the cloud, e.g. <c>anthropic/claude-haiku-5-5</c>.</param>
/// <param name="Channel">Same as in <see cref="KeywordResponse"/>.</param>
public sealed record KeywordDetailsResponse(
    int Id,
    string Text,
    string? Description,
    string Status,
    DateTimeOffset RegisteredAt,
    IReadOnlyList<KeywordTermResponse> Terms,
    int GenerationAttempts,
    string? FailureReason,
    string? CloudModel,
    DateTimeOffset? CloudGeneratedAt,
    KeywordChannelResponse? Channel = null);

/// <param name="Kind"><c>Synonym</c>, <c>Related</c>, <c>Generic</c> or <c>Negative</c>.</param>
/// <param name="Weight">From 0 to 1; null for <c>Negative</c>, which excludes the article instead.</param>
public sealed record KeywordTermResponse(string Term, string Kind, decimal? Weight);

/// <param name="NextAfter">Pass it as <c>after</c> to read the next page. Null on the last page.</param>
public sealed record KeywordPageResponse(IReadOnlyList<KeywordResponse> Items, int? NextAfter);
