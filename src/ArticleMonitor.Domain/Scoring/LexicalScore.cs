namespace ArticleMonitor.Domain.Scoring;

/// <summary>How much an article is about a keyword by the words it uses, from 0 to 1, with what matched.</summary>
public sealed class LexicalScore
{
    /// <summary>Below this, a score is noise (a generic term in a footer link) and is not stored.</summary>
    public const decimal MinStored = 0.05m;

    public const int Decimals = 2;

    private LexicalScore(decimal value, IReadOnlyList<TermMatch> matches)
    {
        Value = value;
        Matches = matches;
    }

    public static LexicalScore None { get; } = new(0m, []);

    /// <summary>From 0 to 1, with two decimals.</summary>
    public decimal Value { get; }

    /// <summary>The positive terms found, the strongest evidence first. Empty for a score of 0.</summary>
    public IReadOnlyList<TermMatch> Matches { get; }

    public bool IsStored => Value >= MinStored;

    internal static LexicalScore From(double value, IReadOnlyList<TermMatch> matches) =>
        new((decimal)Math.Round(value, Decimals, MidpointRounding.AwayFromZero), matches);
}
