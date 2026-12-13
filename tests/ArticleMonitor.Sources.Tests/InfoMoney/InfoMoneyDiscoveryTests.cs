using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.InfoMoney;

namespace ArticleMonitor.Sources.Tests.InfoMoney;

public class InfoMoneyDiscoveryTests : PagedRssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_every_page()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        // 3 items on each page; one of the second was on the first.
        Assert.Equal(5, articles.Count);
    }

    protected override string Module => "InfoMoney";

    protected override FeedSource Feed => InfoMoneySourceModule.Feed;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new InfoMoneySourceModule(httpClientFactory).Discoverer;
}
