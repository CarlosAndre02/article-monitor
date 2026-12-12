using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.MeioBit;

namespace ArticleMonitor.Sources.Tests.MeioBit;

public class MeioBitDiscoveryTests : RssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_the_feed()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.Equal(2, articles.Count);
    }

    protected override string Module => "MeioBit";

    protected override IReadOnlyList<FeedSource> Feeds => MeioBitSourceModule.Feeds;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new MeioBitSourceModule(httpClientFactory).Discoverer;
}
