using System.ComponentModel.DataAnnotations;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Scoring;

/// <summary>
/// How the relevance combines the lexical score with the similarity (ADR 0012). The similarity marks depend on the
/// embedding model: changing it means calibrating them again with the <c>score</c> command.
/// </summary>
public sealed class RelevanceOptions
{
    public const string SectionName = "Relevance";

    /// <summary>The share of the lexical score; the semantic score gets the rest.</summary>
    [Range(0.0, 1.0)]
    public double LexicalWeight { get; set; } = 0.5;

    /// <summary>Where an unrelated article sits: no semantic match at all.</summary>
    [Range(-1.0, 1.0)]
    public double SimilarityLow { get; set; } = 0.12;

    /// <summary>Where an article clearly about the topic sits: a full semantic match.</summary>
    [Range(-1.0, 1.0)]
    public double SimilarityHigh { get; set; } = 0.50;

    public bool TryCreateWeights(out RelevanceWeights? weights) =>
        RelevanceWeights.TryCreate(LexicalWeight, SimilarityLow, SimilarityHigh, out weights);
}
