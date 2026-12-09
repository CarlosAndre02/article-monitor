using System.Globalization;
using System.Text;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Domain.Scoring;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Application.Scoring;

/// <summary>
/// What the stored scores depend on: the lexical rule, the relevance weights and the embedding model. Its
/// <see cref="Version"/> changes with any of them, so a new configuration or model scores every keyword again
/// instead of mixing old and new scores.
/// </summary>
public sealed class ScoringRule
{
    private const uint FnvOffsetBasis = 2166136261;
    private const uint FnvPrime = 16777619;

    public ScoringRule(IOptions<RelevanceOptions> options, ITextEmbedder embedder)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(embedder);

        Weights = options.Value.TryCreateWeights(out var weights)
            ? weights!
            : throw new InvalidOperationException("The Relevance configuration is invalid.");
        EmbeddingModel = embedder.Model;
        Version = VersionOf(LexicalScorer.Version, Weights, EmbeddingModel);
    }

    public RelevanceWeights Weights { get; }

    /// <summary>Keywords and articles are compared only with embeddings of this model.</summary>
    public string EmbeddingModel { get; }

    /// <summary>Positive, and the same in every process and run for the same rule.</summary>
    public int Version { get; }

    /// <summary>
    /// A stable hash (FNV-1a) of the rule: <see cref="string.GetHashCode()"/> changes from one process to the next.
    /// </summary>
    internal static int VersionOf(int lexicalVersion, RelevanceWeights weights, string embeddingModel)
    {
        var rule = string.Join(
            '|',
            lexicalVersion.ToString(CultureInfo.InvariantCulture),
            weights.LexicalWeight.ToString("R", CultureInfo.InvariantCulture),
            weights.SimilarityLow.ToString("R", CultureInfo.InvariantCulture),
            weights.SimilarityHigh.ToString("R", CultureInfo.InvariantCulture),
            embeddingModel);

        var hash = FnvOffsetBasis;
        foreach (var value in Encoding.UTF8.GetBytes(rule)) hash = unchecked((hash ^ value) * FnvPrime);

        // A keyword holds 0 before its first scoring, so 0 is never a version.
        var version = (int)(hash & int.MaxValue);
        return version == 0 ? 1 : version;
    }
}
