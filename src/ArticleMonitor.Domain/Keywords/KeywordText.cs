using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Domain.Keywords;

/// <summary>
/// A keyword as typed by its owner, plus the key that makes "Inflação" and "inflacao" the same keyword.
/// </summary>
public sealed record KeywordText
{
    public const int MaxLength = 100;

    private KeywordText(string value, string comparisonKey)
    {
        Value = value;
        ComparisonKey = comparisonKey;
    }

    /// <summary>The text shown back, with its original case and accents.</summary>
    public string Value { get; }

    /// <summary>Identity of the keyword: no accents, lower case.</summary>
    public string ComparisonKey { get; }

    /// <summary>False when, once sanitized, the text is too long or has no letter or digit.</summary>
    public static bool TryCreate(string? raw, [NotNullWhen(true)] out KeywordText? text)
    {
        text = null;
        if (raw is null) return false;

        var value = Text.SanitizeTyped(raw);
        if (value.Length > MaxLength || !value.Any(char.IsLetterOrDigit)) return false;

        var comparisonKey = Text.FoldForComparison(value);
        if (comparisonKey.Length > MaxLength) return false;

        text = new KeywordText(value, comparisonKey);
        return true;
    }

    /// <summary>
    /// Part of a keyword typed in a search, cleaned and folded like a <see cref="ComparisonKey"/>, so "infla" finds
    /// "Inflação". Empty when nothing is left. Not validated as a keyword: "%" is a search with no match.
    /// </summary>
    public static string FoldForSearch(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        return Text.FoldForComparison(Text.SanitizeTyped(raw));
    }

    /// <summary>A text already accepted once, such as a stored keyword. Throws when it is not valid.</summary>
    public static KeywordText From(string value) =>
        TryCreate(value, out var text)
            ? text
            : throw new ArgumentException($"Invalid keyword '{value}'.", nameof(value));

    public override string ToString() => Value;
}
