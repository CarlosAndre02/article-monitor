using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.UnitTests.Contracts;

/// <summary>The clients refuse a text by these limits before sending it, so they must be the domain's.</summary>
public class KeywordLimitsTests
{
    [Fact]
    public void Limits_are_the_domains() =>
        Assert.Equal(
            (KeywordText.MaxLength, KeywordDescription.MaxLength),
            (KeywordLimits.TextMaxLength, KeywordLimits.DescriptionMaxLength));
}
