using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.InfoMoney;
using ArticleMonitor.Sources.OAntagonista;

namespace ArticleMonitor.LiveTests;

/// <summary>
/// The feeds read page by page keep only their latest items: without the second page, a source would lose what was
/// published between two runs. Checks that the site still pages the feed.
/// </summary>
public sealed class PagedFeedsLiveTests(LiveSources sources) : IClassFixture<LiveSources>
{
    private static readonly Dictionary<string, FeedSource> FeedsBySource = new()
    {
        ["InfoMoney"] = InfoMoneySourceModule.Feed,
        ["O Antagonista"] = OAntagonistaSourceModule.Feed,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Sources => [.. FeedsBySource.Keys];

    [Theory(Explicit = true)]
    [MemberData(nameof(Sources))]
    public async Task The_second_page_goes_on_where_the_first_ends(string source)
    {
        var feed = FeedsBySource[source];

        var firstPage = await ReadAsync(feed, pages: 1);
        var twoPages = await ReadAsync(feed, pages: 2);

        Assert.True(twoPages.Count > firstPage.Count, $"The second page added nothing to {firstPage.Count} items.");
        var dates = twoPages.Select(article => article.PublishedAt).OfType<DateTimeOffset>().ToList();
        Assert.Equal(dates.OrderByDescending(date => date), dates);
    }

    private async Task<List<DiscoveredArticle>> ReadAsync(FeedSource feed, int pages)
    {
        var context = new DiscoveryContext(previousState: null);
        var articles = await new PagedRssDiscoverer(sources.HttpClientFactory, feed, maxPages: pages)
            .DiscoverAsync(context, Ct)
            .ToListAsync(Ct);

        Assert.True(context.Failures.Count == 0, string.Join(Environment.NewLine, context.Failures));
        return articles;
    }
}
