using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.AgenciaPublica;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.Tests.AgenciaPublica;

public class AgenciaPublicaDiscoveryTests : RssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_the_feed()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        // 3 items: the podcast episode is left out.
        Assert.Equal(2, articles.Count);
    }

    [Fact]
    public async Task Leaves_out_podcast_episodes()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.DoesNotContain(articles, article => article.Url.Contains("/podcast/", StringComparison.Ordinal));
    }

    protected override string Module => "AgenciaPublica";

    protected override IReadOnlyList<FeedSource> Feeds => AgenciaPublicaSourceModule.Feeds;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new AgenciaPublicaSourceModule(httpClientFactory).Discoverer;
}
