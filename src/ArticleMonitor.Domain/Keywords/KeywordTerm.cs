using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Domain.Keywords;

/// <summary>
/// One term of a keyword's cloud. Positive terms weigh from 0 to 1; a negative one has no weight, because it
/// excludes the article instead of scoring it.
/// </summary>
public sealed record KeywordTerm
{
    public const int MaxLength = KeywordText.MaxLength;
    public const decimal MaxWeight = 1m;
    public const int WeightDecimals = 2;

    private KeywordTerm(string term, string comparisonKey, TermKind kind, decimal? weight)
    {
        Term = term;
        ComparisonKey = comparisonKey;
        Kind = kind;
        Weight = weight;
    }

    public string Term { get; }

    /// <summary>No accents, lower case: "Selic" and "selic" are the same term.</summary>
    public string ComparisonKey { get; }

    public TermKind Kind { get; }

    /// <summary>From 0 to 1, with two decimals; null only for <see cref="TermKind.Negative"/>.</summary>
    public decimal? Weight { get; }

    /// <summary>
    /// False when the sanitized term is too long or has no letter or digit, the kind is unknown, a positive term
    /// has no weight or one outside 0 to 1, or a negative term has a weight.
    /// </summary>
    public static bool TryCreate(
        string? raw, TermKind kind, decimal? weight, [NotNullWhen(true)] out KeywordTerm? term)
    {
        term = null;
        if (raw is null || !Enum.IsDefined(kind) || !IsValidWeight(kind, weight)) return false;

        var value = Text.SanitizeTyped(raw);
        if (value.Length > MaxLength || !value.Any(char.IsLetterOrDigit)) return false;

        var comparisonKey = Text.FoldForComparison(value);
        if (comparisonKey.Length > MaxLength) return false;

        var rounded = weight is { } positive ? Math.Round(positive, WeightDecimals) : (decimal?)null;
        term = new KeywordTerm(value, comparisonKey, kind, rounded);
        return true;
    }

    private static bool IsValidWeight(TermKind kind, decimal? weight) =>
        kind == TermKind.Negative ? weight is null : weight is >= 0m and <= MaxWeight;

    public override string ToString() => Term;
}
