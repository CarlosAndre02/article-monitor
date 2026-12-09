namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The relevance of an article for a keyword (ADR 0012): a weighted average of the lexical score and the similarity
/// of their embeddings. When the two disagree the relevance lands between them, which lowers an article that only
/// mentions a term and raises one about the topic in other words.
/// </summary>
public static class RelevanceScorer
{
    public static RelevanceScore Compose(LexicalScore lexical, double similarity, RelevanceWeights weights)
    {
        ArgumentNullException.ThrowIfNull(lexical);
        ArgumentNullException.ThrowIfNull(weights);

        var semantic = Math.Clamp(
            (similarity - weights.SimilarityLow) / (weights.SimilarityHigh - weights.SimilarityLow), 0, 1);
        var value = (weights.LexicalWeight * (double)lexical.Value) + ((1 - weights.LexicalWeight) * semantic);

        // The keyword itself in the title or the lead stays a strong sign, whatever the embedding says.
        if (lexical.KeywordInHeadline) value = Math.Max(value, LexicalScorer.KeywordInHeadlineFloor);

        return new RelevanceScore(Round(value), lexical, Round(semantic));
    }

    private static decimal Round(double value) =>
        (decimal)Math.Round(value, LexicalScore.Decimals, MidpointRounding.AwayFromZero);
}
