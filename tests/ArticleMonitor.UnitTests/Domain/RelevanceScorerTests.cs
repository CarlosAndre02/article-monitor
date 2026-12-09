using ArticleMonitor.Domain.Scoring;
using CsCheck;

namespace ArticleMonitor.UnitTests.Domain;

/// <summary>
/// The cases come from the embedding comparison of 2026-12-09 (docs/adr/analyses/modelos-embedding.md), with the
/// configured weights: half lexical, similarity rescaled from 0.12 to 0.40.
/// </summary>
public class RelevanceScorerTests
{
    private static readonly RelevanceWeights Weights = RelevanceWeights.From(0.5, 0.12, 0.40);

    [Theory]
    [InlineData(0.60, 0.349, 0.82, 0.71)] // about the topic in few terms: raised
    [InlineData(0.52, 0.153, 0.12, 0.32)] // mentions the topic, is about another: lowered
    [InlineData(0.57, 0.196, 0.27, 0.42)] // mentions the product in the body only: lowered
    [InlineData(0.41, 0.374, 0.91, 0.66)] // related topic in other words: raised
    public void The_relevance_averages_the_lexical_and_the_semantic_scores(
        double lexical, double similarity, double semantic, double relevance)
    {
        var score = RelevanceScorer.Compose(Lexical(lexical), similarity, Weights);

        Assert.Equal(((decimal)semantic, (decimal)relevance), (score.Semantic, score.Value));
        Assert.Equal((decimal)lexical, score.Lexical.Value);
    }

    [Theory]
    [InlineData(-0.2, 0.0)]
    [InlineData(0.12, 0.0)]
    [InlineData(0.40, 1.0)]
    [InlineData(0.95, 1.0)]
    public void The_similarity_counts_nothing_below_the_low_mark_and_fully_above_the_high_one(
        double similarity, double semantic) =>
        Assert.Equal((decimal)semantic, RelevanceScorer.Compose(Lexical(0.5), similarity, Weights).Semantic);

    [Fact]
    public void The_keyword_in_the_title_or_lead_keeps_its_floor_whatever_the_embedding_says()
    {
        var score = RelevanceScorer.Compose(Lexical(0.8, keywordInHeadline: true), similarity: 0, Weights);

        Assert.Equal((decimal)LexicalScorer.KeywordInHeadlineFloor, score.Value);
    }

    [Fact]
    public void Above_the_floor_the_keyword_in_the_headline_averages_like_any_other()
    {
        var score = RelevanceScorer.Compose(Lexical(0.96, keywordInHeadline: true), similarity: 0.598, Weights);

        Assert.Equal(0.98m, score.Value);
    }

    [Fact]
    public void The_lexical_weight_decides_how_much_each_part_counts()
    {
        Assert.Equal(0.6m, RelevanceScorer.Compose(Lexical(0.6), 0.40, RelevanceWeights.From(1, 0.12, 0.40)).Value);
        Assert.Equal(1m, RelevanceScorer.Compose(Lexical(0.6), 0.40, RelevanceWeights.From(0, 0.12, 0.40)).Value);
    }

    [Fact]
    public void Only_a_stored_lexical_score_makes_a_stored_relevance()
    {
        Assert.True(RelevanceScorer.Compose(Lexical(0.05), 0.4, Weights).IsStored);
        Assert.False(RelevanceScorer.Compose(Lexical(0.04), 0.4, Weights).IsStored);
    }

    [Fact]
    public void The_relevance_stays_between_zero_and_one_and_a_higher_similarity_never_lowers_it() =>
        Gen.Select(Gen.Double[0, 1], Gen.Double[-1, 1], Gen.Double[-1, 1], Gen.Double[0, 1]).Sample(
            (lexical, first, second, weight) =>
            {
                var weights = RelevanceWeights.From(weight, 0.12, 0.40);
                var lower = RelevanceScorer.Compose(Lexical(lexical), Math.Min(first, second), weights).Value;
                var higher = RelevanceScorer.Compose(Lexical(lexical), Math.Max(first, second), weights).Value;

                Assert.InRange(lower, 0m, 1m);
                Assert.True(higher >= lower, $"{higher} < {lower}");
            },
            iter: 2_000);

    private static LexicalScore Lexical(double value, bool keywordInHeadline = false) =>
        LexicalScore.From(value, [], keywordInHeadline);
}
