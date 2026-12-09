using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Scoring;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.UnitTests.Application;

public class ScoringRuleTests
{
    private static readonly RelevanceWeights Weights = RelevanceWeights.From(0.5, 0.12, 0.40);

    [Fact]
    public void The_version_is_the_same_in_every_process_for_the_same_rule() =>
        // A fixed value: string.GetHashCode would change it from one run to the next, restarting every keyword.
        Assert.Equal(1_748_282_792, ScoringRule.VersionOf(1, Weights, "ollama/embeddinggemma@256"));

    [Fact]
    public void Any_part_of_the_rule_changes_the_version()
    {
        var version = ScoringRule.VersionOf(1, Weights, "ollama/embeddinggemma@256");

        Assert.All(
            new[]
            {
                ScoringRule.VersionOf(2, Weights, "ollama/embeddinggemma@256"),
                ScoringRule.VersionOf(1, RelevanceWeights.From(0.6, 0.12, 0.40), "ollama/embeddinggemma@256"),
                ScoringRule.VersionOf(1, RelevanceWeights.From(0.5, 0.10, 0.40), "ollama/embeddinggemma@256"),
                ScoringRule.VersionOf(1, RelevanceWeights.From(0.5, 0.12, 0.45), "ollama/embeddinggemma@256"),
                ScoringRule.VersionOf(1, Weights, "ollama/embeddinggemma@512"),
            },
            other => Assert.NotEqual(version, other));
    }

    [Fact]
    public void The_rule_takes_the_configured_weights_and_the_embedder_model()
    {
        var options = new RelevanceOptions { LexicalWeight = 0.5, SimilarityLow = 0.12, SimilarityHigh = 0.40 };
        var rule = new ScoringRule(Options.Create(options), new FakeTextEmbedder());

        Assert.Equal((Weights, FakeTextEmbedder.FakeModel), (rule.Weights, rule.EmbeddingModel));
        Assert.Equal(ScoringRule.VersionOf(LexicalScorer.Version, Weights, FakeTextEmbedder.FakeModel), rule.Version);
        Assert.True(rule.Version > 0);
    }

    [Fact]
    public void Invalid_weights_never_make_a_rule() =>
        Assert.Throws<InvalidOperationException>(() => new ScoringRule(
            Options.Create(new RelevanceOptions { SimilarityLow = 0.5, SimilarityHigh = 0.4 }),
            new FakeTextEmbedder()));
}
