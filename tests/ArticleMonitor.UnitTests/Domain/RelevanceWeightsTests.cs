using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.UnitTests.Domain;

public class RelevanceWeightsTests
{
    [Theory]
    [InlineData(0, -1, 1)]
    [InlineData(1, 0.12, 0.40)]
    [InlineData(0.5, -0.5, -0.4)]
    public void Weights_within_their_ranges_are_accepted(double lexical, double low, double high) =>
        Assert.True(RelevanceWeights.TryCreate(lexical, low, high, out _));

    [Theory]
    [InlineData(-0.01, 0.12, 0.40)]
    [InlineData(1.01, 0.12, 0.40)]
    [InlineData(0.5, -1.01, 0.40)]
    [InlineData(0.5, 0.12, 1.01)]
    [InlineData(0.5, 0.40, 0.40)]
    [InlineData(0.5, 0.40, 0.12)]
    [InlineData(double.NaN, 0.12, 0.40)]
    [InlineData(0.5, double.NaN, 0.40)]
    public void Weights_out_of_range_or_with_the_low_mark_not_below_the_high_one_are_refused(
        double lexical, double low, double high)
    {
        Assert.False(RelevanceWeights.TryCreate(lexical, low, high, out _));
        Assert.Throws<ArgumentException>(() => RelevanceWeights.From(lexical, low, high));
    }
}
