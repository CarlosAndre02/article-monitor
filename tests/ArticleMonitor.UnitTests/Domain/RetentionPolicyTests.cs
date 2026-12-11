using ArticleMonitor.Domain.Articles;

namespace ArticleMonitor.UnitTests.Domain;

public class RetentionPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_graces_add_up_after_the_window()
    {
        var policy = new RetentionPolicy(
            TimeSpan.FromDays(14), TimeSpan.FromDays(7), TimeSpan.FromDays(7), minRelevance: 0.6m);

        Assert.Equal(Now.AddDays(-14), policy.ContentCutoff(Now));
        Assert.Equal(Now.AddDays(-21), policy.RelevantContentCutoff(Now));
        Assert.Equal(Now.AddDays(-28), policy.DeletionCutoff(Now));
    }

    [Fact]
    public void Graces_of_zero_make_the_cutoffs_meet()
    {
        var policy = new RetentionPolicy(TimeSpan.FromDays(14), TimeSpan.Zero, TimeSpan.Zero, minRelevance: 0.6m);

        Assert.Equal(policy.ContentCutoff(Now), policy.DeletionCutoff(Now));
    }

    [Theory]
    [InlineData(0, 7, 7, 0.6)]
    [InlineData(14, -1, 7, 0.6)]
    [InlineData(14, 7, -1, 0.6)]
    [InlineData(14, 7, 7, -0.01)]
    [InlineData(14, 7, 7, 1.01)]
    public void Rejects_an_invalid_policy(int windowDays, int relevantGraceDays, int metadataGraceDays, double min)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetentionPolicy(
            TimeSpan.FromDays(windowDays),
            TimeSpan.FromDays(relevantGraceDays),
            TimeSpan.FromDays(metadataGraceDays),
            (decimal)min));
    }
}
