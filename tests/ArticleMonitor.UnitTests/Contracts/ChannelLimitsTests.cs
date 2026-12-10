using ArticleMonitor.Application.Channels;
using ArticleMonitor.Contracts.Channels;

namespace ArticleMonitor.UnitTests.Contracts;

/// <summary>The bot tells how many articles the digest holds, so it must be the API's.</summary>
public class ChannelLimitsTests
{
    [Fact]
    public void The_digest_size_is_the_apis() => Assert.Equal(ChannelDelivery.DigestSize, ChannelLimits.DigestSize);
}
