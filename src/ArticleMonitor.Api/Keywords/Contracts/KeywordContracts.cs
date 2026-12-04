namespace ArticleMonitor.Api.Keywords.Contracts;

// What the API's clients see. Kept apart from the domain types, so a client depends on these records only.

public sealed record RegisterKeywordRequest(string? Text, string? Description);

/// <param name="Status"><c>Pending</c> until the keyword's term cloud is generated.</param>
public sealed record KeywordResponse(
    int Id,
    string Text,
    string? Description,
    string Status,
    DateTimeOffset RegisteredAt);

/// <param name="NextAfter">Pass it as <c>after</c> to read the next page. Null on the last page.</param>
public sealed record KeywordPageResponse(IReadOnlyList<KeywordResponse> Items, int? NextAfter);
