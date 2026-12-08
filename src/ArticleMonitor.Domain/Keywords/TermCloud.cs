using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Domain.Keywords;

/// <summary>The terms an article is scored by for one keyword, at least one of them positive.</summary>
public sealed class TermCloud
{
    public const int MaxTerms = 30;
    public const int MaxNegatives = 5;

    private TermCloud(IReadOnlyList<KeywordTerm> terms) => Terms = terms;

    public IReadOnlyList<KeywordTerm> Terms { get; }

    /// <summary>
    /// Repeated terms and the keyword itself are dropped: the keyword's own match is scored apart. Past the
    /// limits, the first <see cref="MaxNegatives"/> negatives are kept and the positives with the highest weights
    /// fill the rest of <see cref="MaxTerms"/>: a model that miscounts still yields a cloud.
    /// False when any candidate is invalid or no positive term is left.
    /// </summary>
    public static bool TryCreate(
        KeywordText keyword, IEnumerable<TermCandidate> candidates, [NotNullWhen(true)] out TermCloud? cloud)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        ArgumentNullException.ThrowIfNull(candidates);
        cloud = null;

        var terms = new List<KeywordTerm>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { keyword.ComparisonKey };
        foreach (var candidate in candidates)
        {
            if (!KeywordTerm.TryCreate(candidate.Term, candidate.Kind, candidate.Weight, out var term)) return false;
            if (seen.Add(term.ComparisonKey)) terms.Add(term);
        }

        var negatives = terms.Where(term => term.Kind == TermKind.Negative).Take(MaxNegatives).ToList();
        var positives = terms
            .Where(term => term.Kind != TermKind.Negative)
            .OrderByDescending(term => term.Weight)
            .Take(MaxTerms - negatives.Count)
            .ToList();
        if (positives.Count == 0) return false;

        cloud = new TermCloud([.. positives, .. negatives]);
        return true;
    }
}
