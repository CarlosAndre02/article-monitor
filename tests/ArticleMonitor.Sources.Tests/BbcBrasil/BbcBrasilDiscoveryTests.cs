using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.BbcBrasil;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.Tests.BbcBrasil;

public class BbcBrasilDiscoveryTests : RssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_the_feed()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        // 6 items: the URL shortener, the other language service and the video page are left out.
        Assert.Equal(3, articles.Count);
    }

    [Fact]
    public async Task Leaves_out_video_pages()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.DoesNotContain(articles, article => article.Url.Contains("/watch/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Leaves_out_items_outside_the_brazilian_service()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.All(articles, article => Assert.StartsWith(
            "https://www.bbc.com/portuguese/", article.Url, StringComparison.Ordinal));
    }

    protected override string Module => "BbcBrasil";

    protected override IReadOnlyList<FeedSource> Feeds => BbcBrasilSourceModule.Feeds;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new BbcBrasilSourceModule(httpClientFactory).Discoverer;
}
