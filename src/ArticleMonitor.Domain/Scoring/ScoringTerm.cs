using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Domain.Scoring;

/// <summary>A term of a keyword's cloud, or the keyword itself, as the analyzed tokens to find in an article.</summary>
public sealed class ScoringTerm
{
    private ScoringTerm(string term, IReadOnlyList<string> tokens, TermKind kind, double weight, bool isKeyword)
    {
        Term = term;
        Tokens = tokens;
        Kind = kind;
        Weight = weight;
        IsKeyword = isKeyword;
    }

    /// <summary>The term as shown in the explanation.</summary>
    public string Term { get; }

    /// <summary>Matched only in this order and in a row. Empty when the analyzer kept nothing: never matches.</summary>
    public IReadOnlyList<string> Tokens { get; }

    public TermKind Kind { get; }

    /// <summary>From 0 to 1; 0 for a negative term, which excludes instead of scoring.</summary>
    public double Weight { get; }

    public bool IsKeyword { get; }

    public bool IsNegative => Kind == TermKind.Negative;

    /// <summary>The keyword itself: left out of its cloud, it weighs as much as a term can.</summary>
    public static ScoringTerm ForKeyword(string keyword, IReadOnlyList<string> tokens)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
        ArgumentNullException.ThrowIfNull(tokens);
        return new ScoringTerm(keyword, tokens, TermKind.Synonym, (double)KeywordTerm.MaxWeight, isKeyword: true);
    }

    public static ScoringTerm For(KeywordTerm term, IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(term);
        ArgumentNullException.ThrowIfNull(tokens);
        return new ScoringTerm(term.Term, tokens, term.Kind, (double)(term.Weight ?? 0m), isKeyword: false);
    }
}
