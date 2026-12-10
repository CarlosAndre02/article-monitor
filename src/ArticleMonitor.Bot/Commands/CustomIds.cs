using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ArticleMonitor.Bot.Commands;

// A button carries what its handler needs in its custom id, so the bot keeps no state between messages. The id
// comes back in an interaction: it is parsed, never trusted, and a malformed one is refused.

/// <summary>The next page of a search: <c>search-more:{keywordId}:{minPercent}:{after}</c>.</summary>
internal sealed record SearchPageId(int KeywordId, int MinPercent, long After)
{
    public const string Prefix = "search-more:";

    public string ToCustomId() => FormattableString.Invariant($"{Prefix}{KeywordId}:{MinPercent}:{After}");

    /// <param name="captured">What follows the prefix.</param>
    public static bool TryParse(string? captured, [NotNullWhen(true)] out SearchPageId? id)
    {
        id = null;
        if (captured?.Split(':') is not [var keyword, var min, var after]) return false;
        if (!CustomIds.TryParsePositive(keyword, out var keywordId)) return false;
        if (!CustomIds.TryParseInt(min, out var minPercent) || minPercent > 100) return false;
        if (!long.TryParse(after, NumberStyles.None, CultureInfo.InvariantCulture, out var afterId) || afterId < 1)
            return false;

        id = new SearchPageId(keywordId, minPercent, afterId);
        return true;
    }
}

internal static class CustomIds
{
    /// <summary>The next page of the keyword list: <c>keywords-more:{after}</c>.</summary>
    public const string KeywordsMore = "keywords-more:";

    /// <summary>Confirms the removal of a keyword: <c>keyword-remove:{id}</c>.</summary>
    public const string KeywordRemove = "keyword-remove:";

    public const string KeywordRemoveCancel = "keyword-remove-cancel";

    /// <summary>Generates a keyword's term cloud right away: <c>keyword-generate:{id}</c>.</summary>
    public const string KeywordGenerate = "keyword-generate:";

    public static string For(string prefix, int id) => FormattableString.Invariant($"{prefix}{id}");

    /// <summary>The id a button carries after its prefix, e.g. the keyword of <c>keyword-remove:12</c>.</summary>
    public static bool TryParsePositive(string? captured, out int id) =>
        TryParseInt(captured, out id) && id > 0;

    public static bool TryParseInt(string? captured, out int value) =>
        int.TryParse(captured, NumberStyles.None, CultureInfo.InvariantCulture, out value);
}
