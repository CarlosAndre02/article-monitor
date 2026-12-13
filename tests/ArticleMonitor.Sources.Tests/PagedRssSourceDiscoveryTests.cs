using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests;

/// <summary>
/// Discovery tests of a module that reads its feed with the PagedRssDiscoverer: serves the first page from
/// <c>feed.xml</c> and page N from <c>feed-N.xml</c>, as long as there is one; the next page answers 404.
/// </summary>
public abstract class PagedRssSourceDiscoveryTests : ArticleDiscovererContractTests
{
    /// <summary>The module folder, where the fixtures are.</summary>
    protected abstract string Module { get; }

    protected abstract FeedSource Feed { get; }

    protected override void ServeFixtures(StubHttpHandler http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.RespondWithContent(Feed.Url, SourceFixtures.Read(Module, "feed.xml"), "application/xml");
        for (var page = 2; SourceFixtures.Exists(Module, $"feed-{page}.xml"); page++)
        {
            var fixture = SourceFixtures.Read(Module, $"feed-{page}.xml");
            http.RespondWithContent(new Uri($"{Feed.Url}?paged={page}"), fixture, "application/xml");
        }
    }
}
