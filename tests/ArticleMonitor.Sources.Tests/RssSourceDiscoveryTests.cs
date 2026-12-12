using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests;

/// <summary>
/// Discovery tests of a module that reads its feeds with the RssDiscoverer: serves each feed from the fixture named
/// after the last segment of its URL ("…/feed/" → "feed.xml", "…/rss.xml" → "rss.xml").
/// </summary>
public abstract class RssSourceDiscoveryTests : ArticleDiscovererContractTests
{
    /// <summary>The module folder, where the fixtures are.</summary>
    protected abstract string Module { get; }

    protected abstract IReadOnlyList<FeedSource> Feeds { get; }

    protected override void ServeFixtures(StubHttpHandler http)
    {
        ArgumentNullException.ThrowIfNull(http);
        foreach (var feed in Feeds)
        {
            http.RespondWithContent(feed.Url, SourceFixtures.Read(Module, FixtureName(feed.Url)), "application/xml");
        }
    }

    private static string FixtureName(Uri feedUrl) =>
        Path.GetFileNameWithoutExtension(feedUrl.Segments[^1].TrimEnd('/')) + ".xml";
}
