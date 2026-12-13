using System.Globalization;
using System.Net;
using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Sources.Common.Rss;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests.Common;

public class PagedRssDiscovererTests : ArticleDiscovererContractTests
{
    private const string ETag = "\"page-1\"";

    private static readonly FeedSource Feed = new("Geral", new Uri("https://news.example/feed/"));
    private static readonly DateTimeOffset Newest = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_page_after_page_until_the_feed_ends()
    {
        var articles = await DiscoverAllAsync(ServedFixtures(), new DiscoveryContext(previousState: null));

        // Article 3 was pushed from page 1 to page 2 by a newer one, and is listed once.
        Assert.Equal([Url(1), Url(2), Url(3), Url(4), Url(5)], articles.Select(article => article.Url));
    }

    [Fact]
    public async Task Requests_a_page_only_when_the_consumer_asks_for_more()
    {
        var http = ServedFixtures();

        await foreach (var article in Discoverer(http).DiscoverAsync(new DiscoveryContext(null), Ct))
        {
            if (article.Url == Url(3)) break;
        }

        Assert.Equal([Feed.Url], http.Requests.Select(request => request.RequestUri));
    }

    [Fact]
    public async Task An_unchanged_first_page_means_nothing_new()
    {
        var previousRun = new DiscoveryContext(previousState: null);
        await DiscoverAllAsync(ServedFixtures(), previousRun);
        var http = new StubHttpHandler().Respond(Feed.Url, request => new HttpResponseMessage(
            request.Headers.IfNoneMatch.Any(tag => tag.Tag == ETag) ? HttpStatusCode.NotModified : HttpStatusCode.OK));
        var context = new DiscoveryContext(previousRun.NextState);

        var articles = await DiscoverAllAsync(http, context);

        Assert.Empty(articles);
        Assert.Single(http.Requests);
        Assert.Equal(previousRun.NextState, context.NextState);
    }

    [Fact]
    public async Task Keeps_the_first_page_validators_even_when_the_consumer_stops_at_its_first_item()
    {
        var context = new DiscoveryContext(previousState: null);

        await foreach (var _ in Discoverer(ServedFixtures()).DiscoverAsync(context, Ct)) break;

        Assert.Contains("page-1", context.NextState, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_later_page_that_fails_is_reported_and_keeps_the_previous_state()
    {
        var http = new StubHttpHandler()
            .RespondWithContent(Feed.Url, Rss(1, 2), "application/xml", ETag)
            .RespondWithStatus(PageUrl(2), HttpStatusCode.ServiceUnavailable);
        var context = new DiscoveryContext("{}");

        var articles = await DiscoverAllAsync(http, context);

        Assert.Equal([Url(1), Url(2)], articles.Select(article => article.Url));
        Assert.Contains("page 2: HTTP 503", Assert.Single(context.Failures), StringComparison.Ordinal);
        Assert.Equal("{}", context.NextState);
    }

    [Fact]
    public async Task A_site_that_ignores_the_page_number_ends_the_feed()
    {
        var http = new StubHttpHandler()
            .RespondWithContent(Feed.Url, Rss(1, 2), "application/xml")
            .RespondWithContent(PageUrl(2), Rss(1, 2), "application/xml");

        var articles = await DiscoverAllAsync(http, new DiscoveryContext(previousState: null));

        Assert.Equal(2, articles.Count);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task Stops_at_the_page_limit()
    {
        var discoverer = new PagedRssDiscoverer(new StubHttpClientFactory(ServedFixtures()), Feed, maxPages: 1);

        var articles = await discoverer.DiscoverAsync(new DiscoveryContext(null), Ct).ToListAsync(Ct);

        Assert.Equal(3, articles.Count);
    }

    [Fact]
    public async Task Goes_on_past_a_page_whose_items_are_all_left_out()
    {
        var discoverer = new PagedRssDiscoverer(
            new StubHttpClientFactory(ServedFixtures()), Feed, item => item.Url != Url(1) && item.Url != Url(2));

        var articles = await discoverer.DiscoverAsync(new DiscoveryContext(null), Ct).ToListAsync(Ct);

        Assert.Equal([Url(3), Url(4), Url(5)], articles.Select(article => article.Url));
    }

    [Fact]
    public async Task Adds_the_page_number_to_a_feed_url_with_a_query()
    {
        var feed = new FeedSource("Seção", new Uri("https://news.example/feed/?cat=7"));
        var http = new StubHttpHandler().RespondWithContent(feed.Url, Rss(1), "application/xml");

        await new PagedRssDiscoverer(new StubHttpClientFactory(http), feed)
            .DiscoverAsync(new DiscoveryContext(null), Ct).ToListAsync(Ct);

        Assert.Equal(new Uri("https://news.example/feed/?cat=7&paged=2"), http.Requests[^1].RequestUri);
    }

    protected override IArticleDiscoverer CreateDiscoverer(IHttpClientFactory httpClientFactory) =>
        new PagedRssDiscoverer(httpClientFactory, Feed);

    // Page 1 holds the newest articles; page 3 is past the end.
    protected override void ServeFixtures(StubHttpHandler http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.RespondWithContent(Feed.Url, Rss(1, 2, 3), "application/xml", ETag)
            .RespondWithContent(PageUrl(2), Rss(3, 4, 5), "application/xml")
            .RespondWithStatus(PageUrl(3), HttpStatusCode.NotFound);
    }

    private PagedRssDiscoverer Discoverer(StubHttpHandler http) => new(new StubHttpClientFactory(http), Feed);

    private static Uri PageUrl(int number) => new($"{Feed.Url}?paged={number}");

    private static string Url(int id) => $"https://news.example/{id}/";

    // The higher the id, the older the article.
    private static string Rss(params int[] ids) =>
        $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <rss version="2.0"><channel><title>News</title><link>https://news.example/</link>
        {string.Concat(ids.Select(Item))}
        </channel></rss>
        """;

    private static string Item(int id) =>
        $"<item><title>Artigo {id}</title><link>{Url(id)}</link>"
        + $"<pubDate>{Newest.AddHours(-id).ToString("r", CultureInfo.InvariantCulture)}</pubDate></item>";
}
