namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The lexical score of an article for a keyword (ADR 0008). Each positive term found is evidence worth its weight
/// times where it appeared and how often. The evidence combines as a noisy-OR, <c>1 − Π(1 − evidence)</c>: distinct
/// terms count more than one repeated, a weak term alone stays weak, and the score never leaves 0 to 1.
/// </summary>
public static class LexicalScorer
{
    /// <summary>
    /// Raised whenever a rule or a constant here changes: it is part of the scoring rule's version, so scores of an
    /// older one are computed again.
    /// </summary>
    public const int Version = 1;

    /// <summary>The keyword itself in the title or the lead is a strong sign on its own.</summary>
    public const double KeywordInHeadlineFloor = 0.8;

    public static LexicalScore Score(ScoringText text, IEnumerable<ScoringTerm> terms)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(terms);

        var found = terms
            .Select(term => (Term: term, Match: text.Find(term)))
            .Where(found => found.Match.Total > 0)
            .ToList();

        // A negative term in the body is often a "read also" link to another story, so only the headline excludes.
        if (found.Any(found => found.Term.IsNegative && found.Match.InHeadline)) return LexicalScore.None;

        var evidence = found
            .Where(found => !found.Term.IsNegative)
            .Select(found => (found.Term, found.Match, Strength: Strength(found.Term, found.Match)))
            .OrderByDescending(evidence => evidence.Strength)
            .ToList();

        var score = 1 - evidence.Aggregate(1.0, (doubt, item) => doubt * (1 - item.Strength));
        var keywordInHeadline = evidence.Any(item => item.Term.IsKeyword && item.Match.InHeadline);
        if (keywordInHeadline) score = Math.Max(score, KeywordInHeadlineFloor);

        return LexicalScore.From(score, [.. evidence.Select(item => item.Match)], keywordInHeadline);
    }

    private static double Strength(ScoringTerm term, TermMatch match) =>
        term.Weight * PositionFactor(match.BestField) * FrequencyFactor(match.Total);

    private static double PositionFactor(TextField field) => field switch
    {
        TextField.Title => 1.0,
        TextField.Lead => 0.7,
        _ => 0.4,
    };

    // Saturates quickly: repeating a term adds little, so it cannot stand in for distinct terms.
    private static double FrequencyFactor(int occurrences) => occurrences switch
    {
        1 => 0.8,
        2 => 0.9,
        _ => 1.0,
    };
}
