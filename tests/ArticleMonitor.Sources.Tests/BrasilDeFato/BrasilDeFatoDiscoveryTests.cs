using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.BrasilDeFato;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.Tests.BrasilDeFato;

public class BrasilDeFatoDiscoveryTests : RssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_the_feed()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.Equal(3, articles.Count);
    }

    protected override string Module => "BrasilDeFato";

    protected override IReadOnlyList<FeedSource> Feeds => BrasilDeFatoSourceModule.Feeds;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new BrasilDeFatoSourceModule(httpClientFactory).Discoverer;
}
