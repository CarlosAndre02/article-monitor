using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.OAntagonista;

namespace ArticleMonitor.Sources.Tests.OAntagonista;

public class OAntagonistaDiscoveryTests : PagedRssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_news_and_analysis_of_every_page()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        // 7 items on two pages: the "Lado OA" stories and the video page are left out.
        Assert.Equal(4, articles.Count);
    }

    [Theory]
    [InlineData("/ladooa/")]
    [InlineData("/videos/")]
    public async Task Leaves_out_lado_oa_and_video_pages(string section)
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.DoesNotContain(articles, article => article.Url.Contains(section, StringComparison.Ordinal));
    }

    protected override string Module => "OAntagonista";

    protected override FeedSource Feed => OAntagonistaSourceModule.Feed;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new OAntagonistaSourceModule(httpClientFactory).Discoverer;
}
