using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.ManualDoUsuario;

namespace ArticleMonitor.Sources.Tests.ManualDoUsuario;

public class ManualDoUsuarioDiscoveryTests : RssSourceDiscoveryTests
{
    [Fact]
    public async Task Lists_the_articles_of_the_feed()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        Assert.Equal(2, articles.Count);
    }

    protected override string Module => "ManualDoUsuario";

    protected override IReadOnlyList<FeedSource> Feeds => ManualDoUsuarioSourceModule.Feeds;

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new ManualDoUsuarioSourceModule(httpClientFactory).Discoverer;
}
