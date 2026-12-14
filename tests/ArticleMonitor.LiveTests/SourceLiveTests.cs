using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Pages;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.LiveTests;

/// <summary>
/// A source module against the real site. Catches what the synthetic fixtures cannot: a site changing its feeds, its
/// HTML or its robots.txt. Checks structure only, never specific articles, which change every day.
/// Each source has a subclass that declares the static <c>Feeds</c> and <c>Hosts</c> the theories enumerate.
/// </summary>
public abstract class SourceLiveTests(
    LiveSources sources, SourceDefinition definition, IReadOnlyList<FeedSource> feeds) : IClassFixture<LiveSources>
{
    // Few pages, to keep the tests polite; enough that one odd article does not decide the result.
    private const int ArticlesToRead = 3;

    // A feed sometimes lists an article whose page was taken down. That is the site's problem, not a layout change,
    // so the page is skipped; the cap keeps a feed full of them from turning into a crawl.
    private const int MaxPagesToTry = 2 * ArticlesToRead;

    // As PageFetcher reports a non-success response.
    private const string NotFoundError = "HTTP 404";

    private static readonly int MinExtractedChars = new CollectionOptions().MinExtractedChars;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(Explicit = true)]
    [MemberData("Feeds")]
    public async Task Each_feed_lists_dated_articles_on_the_source(string label)
    {
        var feed = feeds.Single(feed => feed.Label == label);
        var discoverer = new RssDiscoverer(sources.HttpClientFactory, [feed]);

        var (articles, failures) = await DiscoverAsync(discoverer);

        AssertNone(failures);

        // Items off the source's hosts (a newsletter promo on a URL shortener, say) are dropped by the core.
        var onTheSource = articles.Where(article => IsOnTheSource(article.Url)).ToList();
        Assert.NotEmpty(onTheSource);
        Assert.All(onTheSource, article =>
        {
            Assert.True(IsHttpsOnTheSource(article.Url), $"Not an HTTPS URL: {article.Url}");
            Assert.False(string.IsNullOrWhiteSpace(article.Title), $"No title: {article.Url}");
            Assert.True(article.PublishedAt is not null, $"No publication date: {article.Url}");
        });
    }

    // Per host: hosts of one source may share a layout, but either can change it alone, and the busier one would
    // otherwise take every slot of the latest articles.
    [Theory(Explicit = true)]
    [MemberData("Hosts")]
    public async Task The_extractor_reads_the_latest_articles_of_each_host(string host)
    {
        var module = sources.Module(definition.Key.Value);
        var context = new DiscoveryContext(previousState: null);

        // Lazily, as the core reads: a paged feed is only read as far as the pages needed.
        var latestOnHost = await module.Discoverer.DiscoverAsync(context, Ct)
            .Select(article => new Uri(article.Url))
            .Where(url => url.Host == host)
            .Take(MaxPagesToTry)
            .ToListAsync(Ct);
        AssertNone(context.Failures);
        Assert.NotEmpty(latestOnHost);

        var problems = new List<string>();
        var notFound = new List<Uri>();
        var read = 0;
        foreach (var url in latestOnHost.TakeWhile(_ => read < ArticlesToRead))
        {
            var page = await sources.Pages.FetchAsync(url, Ct);
            if (page.Error == NotFoundError)
            {
                notFound.Add(url);
                continue;
            }

            problems.AddRange(Check(module.Extractor, page, url));
            read++;
        }

        Assert.True(read > 0, $"Every page tried was not found: {string.Join(", ", notFound)}");
        AssertNone(problems);
    }

    protected static TheoryData<string> LabelsOf(IReadOnlyList<FeedSource> sourceFeeds) =>
        [.. sourceFeeds.Select(feed => feed.Label)];

    protected static TheoryData<string> HostsOf(SourceDefinition sourceDefinition) =>
        [.. sourceDefinition.AllowedHosts];

    private IEnumerable<string> Check(IArticleContentExtractor extractor, PageFetchResult page, Uri url)
    {
        if (!page.IsFetched) return [$"{url}: page {page.Status} ({page.Error})"];
        // The core keeps only the lead of a page redirected off the source.
        if (!IsOnTheSource(page.FinalUrl.ToString())) return [$"{url}: redirected off the source to {page.FinalUrl}"];

        var result = extractor.Extract(page.Html, url);
        if (!result.IsSuccess) return [$"{url}: extraction failed ({result.FailureReason})"];
        if (result.Text.Length < MinExtractedChars) return [$"{url}: only {result.Text.Length} chars extracted"];
        // A canonical on another site is fine: a republished piece points to its original, and the core then keeps
        // the listed URL. A canonical that is not a URL at all means the extractor read the wrong element.
        if (result.CanonicalUrl is { } canonical && !IsHttps(canonical))
        {
            return [$"{url}: canonical is not an HTTPS URL ({canonical})"];
        }

        return [];
    }

    private static async Task<(IReadOnlyList<DiscoveredArticle> Articles, IReadOnlyList<string> Failures)>
        DiscoverAsync(IArticleDiscoverer discoverer)
    {
        var context = new DiscoveryContext(previousState: null);
        var articles = await discoverer.DiscoverAsync(context, Ct).ToListAsync(Ct);
        return (articles, context.Failures);
    }

    // Assert.Empty truncates long items, and the URL and reason are what says what changed on the site.
    private static void AssertNone(IReadOnlyCollection<string> problems) =>
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));

    private bool IsOnTheSource(string raw) =>
        CanonicalUrl.TryCreate(raw, out var url) && url.IsOnAnyHost(definition.AllowedHosts);

    private bool IsHttpsOnTheSource(string raw) => IsOnTheSource(raw) && IsHttps(raw);

    private static bool IsHttps(string raw) =>
        CanonicalUrl.TryCreate(raw, out _) && raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}
