using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// How the relevance combines the lexical score with the similarity (ADR 0012). The similarity of an embedding model
/// is not a percentage: <see cref="SimilarityLow"/> is where an unrelated article sits and <see cref="SimilarityHigh"/>
/// where one clearly about the topic does, so both are calibrated per model.
/// </summary>
public sealed record RelevanceWeights
{
    private RelevanceWeights(double lexicalWeight, double similarityLow, double similarityHigh)
    {
        LexicalWeight = lexicalWeight;
        SimilarityLow = similarityLow;
        SimilarityHigh = similarityHigh;
    }

    /// <summary>From 0 to 1: the share of the lexical score; the semantic score gets the rest.</summary>
    public double LexicalWeight { get; }

    /// <summary>The similarity that counts as no semantic match at all.</summary>
    public double SimilarityLow { get; }

    /// <summary>The similarity that counts as a full semantic match.</summary>
    public double SimilarityHigh { get; }

    /// <summary>
    /// False when the lexical weight is outside 0 to 1, a similarity is outside −1 to 1, or the low one is not below
    /// the high one.
    /// </summary>
    public static bool TryCreate(
        double lexicalWeight,
        double similarityLow,
        double similarityHigh,
        [NotNullWhen(true)] out RelevanceWeights? weights)
    {
        weights = null;
        if (lexicalWeight is not (>= 0 and <= 1)) return false;
        if (similarityLow is not (>= -1 and <= 1) || similarityHigh is not (>= -1 and <= 1)) return false;
        if (similarityLow >= similarityHigh) return false;

        weights = new RelevanceWeights(lexicalWeight, similarityLow, similarityHigh);
        return true;
    }

    /// <summary>Weights already validated, such as configured ones. Throws when they are not valid.</summary>
    public static RelevanceWeights From(double lexicalWeight, double similarityLow, double similarityHigh) =>
        TryCreate(lexicalWeight, similarityLow, similarityHigh, out var weights)
            ? weights
            : throw new ArgumentException(
                "The lexical weight goes from 0 to 1 and the similarities from −1 to 1, the low one below the high.");
}
