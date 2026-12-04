using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Application.Keywords;

/// <summary>Read side of the keywords.</summary>
public interface IKeywordQueries
{
    /// <summary>
    /// Up to <paramref name="limit"/> keywords in registration order, starting after <paramref name="afterId"/>.
    /// </summary>
    Task<KeywordPage> ListAsync(int? afterId, int limit, CancellationToken cancellationToken);

    Task<KeywordSummary?> FindAsync(int id, CancellationToken cancellationToken);
}

public sealed record KeywordSummary(
    int Id,
    string Text,
    string? Description,
    KeywordStatus Status,
    DateTimeOffset RegisteredAt)
{
    public static KeywordSummary Of(Keyword keyword)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        return new(keyword.Id, keyword.Text, keyword.Description, keyword.Status, keyword.RegisteredAt);
    }
}

/// <summary>A page of keywords. <see cref="NextAfterId"/> is null on the last page.</summary>
public sealed record KeywordPage(IReadOnlyList<KeywordSummary> Items, int? NextAfterId);
