using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Pages;
using ArticleMonitor.Application.Retention;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Sources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

public class CollectSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly InMemoryArticleRepository _articles = new();
    private readonly InMemoryCollectionRunRepository _runs = new();
    private readonly FakePageFetcher _pages = new();
    private readonly RecordingLogger<CollectSource> _logger = new();
    private readonly RecordingOpsAlerts _alerts = new();
    private readonly CollectionOptions _options = new() { KnownStreakToStop = 3 };
    private IFallbackContentExtractor _fallback = new PrefixExtractor("fallback:");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Collects_new_articles_and_completes_the_run()
    {
        var source = NewSource();
        var module = Module([Listed("a", Now.AddHours(-1)), Listed("b", Now.AddHours(-2))]);

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.CatchUp, Ct);

        Assert.Equal(RunStatus.Succeeded, run.Status);
        Assert.Equal(StopReason.EndOfSource, run.StopReason);
        Assert.False(run.PossibleGap);
        Assert.Equal(2, run.Added);
        Assert.All(_articles.Articles, article => Assert.Equal(ContentStatus.Full, article.ContentStatus));
        Assert.Equal(Now.AddHours(-1), source.Watermark);
        Assert.Equal(Now, source.LastCompletedRunStartedAt);
        Assert.Equal("next-state", source.DiscoveryState);
        Assert.Empty(_alerts.Sent);
    }

    [Fact]
    public async Task Counts_an_article_listed_by_two_feeds_once()
    {
        var module = Module([Listed("a?utm_source=politica", Now), Listed("a?utm_source=economia", Now)]);

        var run = await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.Equal(1, run.Added);
        Assert.Equal(1, run.Duplicates);
        Assert.Single(_pages.Requested);
    }

    [Fact]
    public async Task Skips_links_outside_the_source_and_items_without_title()
    {
        var module = Module([Listed("a", Now, host: "other.example"), Listed("b", Now, title: "  ")]);

        var run = await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.Equal(2, run.Skipped);
        Assert.Equal(0, run.Added);
        Assert.Empty(_pages.Requested);
    }

    [Fact]
    public async Task Stops_at_known_articles_without_fetching_them()
    {
        _articles.Seed(Url("b"), Url("c"), Url("d"));
        var module = Module(
        [
            Listed("a", Now.AddHours(-1)), Listed("b", Now.AddHours(-2)), Listed("c", Now.AddHours(-3)),
            Listed("d", Now.AddHours(-4)), Listed("e", Now.AddHours(-5)),
        ]);

        var source = NewSource(watermark: Now.AddHours(-2));

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.Scheduled, Ct);

        Assert.Equal(StopReason.ReachedKnownItems, run.StopReason);
        Assert.Equal(4, run.Discovered);
        Assert.Equal(1, run.Added);
        Assert.Equal(3, run.Duplicates);
        Assert.Equal([new Uri(Url("a"))], _pages.Requested);
    }

    [Fact]
    public async Task Collects_what_an_unfinished_run_left_behind()
    {
        // The unfinished run stored a, b and c, then stopped before reaching d and e.
        _articles.Seed(Url("a"), Url("b"), Url("c"), Url("f"), Url("g"));
        var module = Module(
        [
            Listed("a", Now.AddHours(-1)), Listed("b", Now.AddHours(-2)), Listed("c", Now.AddHours(-3)),
            Listed("d", Now.AddHours(-4)), Listed("e", Now.AddHours(-5)),
            Listed("f", Now.AddHours(-6)), Listed("g", Now.AddHours(-7)),
        ]);
        var source = NewSource(watermark: Now.AddHours(-6));

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.CatchUp, Ct);

        Assert.Equal([new Uri(Url("d")), new Uri(Url("e"))], _pages.Requested);
        Assert.Equal(2, run.Added);
        Assert.False(run.PossibleGap);
    }

    [Fact]
    public async Task Stores_only_the_lead_when_the_page_fails()
    {
        _pages.Serve(Url("a"), PageFetchResult.Failed("HTTP 500"));

        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.PartiallySucceeded, run.Status);
        Assert.Equal(1, run.LeadOnly);
        Assert.Contains("HTTP 500", run.Errors, StringComparison.Ordinal);
        Assert.Equal(ContentStatus.LeadOnly, Assert.Single(_articles.Articles).ContentStatus);
    }

    [Fact]
    public async Task Stores_only_the_lead_when_the_page_redirects_off_the_source()
    {
        var elsewhere = new Uri(Url("a", "other.example"));
        _pages.Serve(Url("a"), PageFetchResult.Fetched("text:" + new string('x', 300), elsewhere));

        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.PartiallySucceeded, run.Status);
        Assert.Equal(1, run.LeadOnly);
        Assert.Contains("redirected off the source to other.example", run.Errors, StringComparison.Ordinal);
        Assert.Equal(ContentStatus.LeadOnly, Assert.Single(_articles.Articles).ContentStatus);
    }

    [Fact]
    public async Task Keeps_the_text_of_a_page_redirected_within_the_source()
    {
        _pages.Serve(Url("a"), PageFetchResult.Fetched("text:" + new string('x', 300), new Uri(Url("a-renamed"))));

        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.Succeeded, run.Status);
        Assert.Equal(ContentStatus.Full, Assert.Single(_articles.Articles).ContentStatus);
    }

    [Fact]
    public async Task Stores_only_the_lead_of_pages_blocked_by_robots()
    {
        _pages.Serve(Url("a"), PageFetchResult.Blocked());

        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.Succeeded, run.Status);
        Assert.Equal(1, run.BlockedByRobots);
        Assert.Equal(1, run.LeadOnly);
    }

    [Fact]
    public async Task Falls_back_to_the_generic_extractor()
    {
        _pages.Serve(Url("a"), PageFetchResult.Fetched("fallback:" + new string('y', 300), new Uri(Url("a"))));

        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Equal(1, run.ExtractionFallbacks);
        Assert.Equal(new string('y', 300), Assert.Single(_articles.Articles).Content);
    }

    [Fact]
    public async Task A_throwing_extractor_costs_only_its_article()
    {
        _fallback = new PrefixExtractor("text:");
        var module = Module([Listed("a", Now)], extractor: new ThrowingExtractor());

        var run = await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.Succeeded, run.Status);
        Assert.Equal(1, run.ExtractionFallbacks);
        Assert.Equal(ContentStatus.Full, Assert.Single(_articles.Articles).ContentStatus);
    }

    [Fact]
    public async Task Keeps_going_when_one_feed_fails()
    {
        var module = Module([Listed("a", Now)], failures: ["Feed Política: HTTP 503"]);

        var run = await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.PartiallySucceeded, run.Status);
        Assert.Equal(1, run.Added);
        Assert.Contains("Feed Política", run.Errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_run_keeps_watermark_and_discovery_state()
    {
        var source = NewSource(watermark: Now.AddHours(-5), state: "old-state");
        var module = Module([], failures: ["Feed Política: timeout", "Feed Economia: timeout"]);

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Equal(Now.AddHours(-5), source.Watermark);
        Assert.Equal("old-state", source.DiscoveryState);
        Assert.Equal(Now, source.LastCompletedRunStartedAt);
    }

    [Fact]
    public async Task A_failed_run_raises_an_alert_with_its_counters()
    {
        var module = Module([], failures: ["Feed Política: timeout", "Feed Economia: timeout"]);

        var run = await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        var alert = Assert.IsType<CollectionRunAlert>(Assert.Single(_alerts.Sent));
        Assert.Equal(new CollectionRunAlert("fake", run.Id, RunStatus.Failed, false, false, 0, 0, 2, 0, 0, 0), alert);
    }

    [Fact]
    public async Task An_interrupted_run_leaves_the_source_for_the_next_run()
    {
        var source = NewSource(watermark: Now.AddHours(-5), state: "old-state");
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _pages.OnFetch = _ => shutdown.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateUseCase().ExecuteAsync(source, Module([Listed("a", Now)]), RunTrigger.Scheduled, shutdown.Token));

        Assert.Equal(RunStatus.Interrupted, Assert.Single(_runs.Runs).Status);
        Assert.Equal(Now.AddHours(-5), source.Watermark);
        Assert.Equal("old-state", source.DiscoveryState);
        Assert.Equal(Now.AddHours(-5), source.LastCompletedRunStartedAt);
        Assert.Empty(_alerts.Sent);
    }

    [Theory]
    [InlineData("https://news.example/canonical", "https://news.example/canonical")]
    [InlineData("https://other.example/canonical", "https://news.example/a")]
    public async Task Uses_the_page_canonical_url_only_when_it_stays_on_the_source(string declared, string expected)
    {
        var module = Module([Listed("a", Now)], extractor: new PrefixExtractor("text:", canonicalUrl: declared));

        await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.Equal(expected, Assert.Single(_articles.Articles).Url);
    }

    [Fact]
    public async Task Ignores_future_dates_for_the_watermark()
    {
        var source = NewSource();
        var module = Module([Listed("a", Now.AddDays(1)), Listed("b", Now.AddHours(-1))]);

        await CreateUseCase().ExecuteAsync(source, module, RunTrigger.Scheduled, Ct);

        Assert.Equal(Now.AddHours(-1), source.Watermark);
    }

    [Fact]
    public async Task A_capped_run_keeps_the_previous_discovery_state()
    {
        _options.MaxItemsPerRun = 1;
        var source = NewSource(watermark: Now.AddDays(-1), state: "old-state");
        var module = Module([Listed("a", Now.AddHours(-1)), Listed("b", Now.AddHours(-2))]);

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.Scheduled, Ct);

        Assert.Equal(StopReason.ReachedItemCap, run.StopReason);
        Assert.True(run.PossibleGap);
        Assert.Equal("old-state", source.DiscoveryState);
        Assert.True(Assert.IsType<CollectionRunAlert>(Assert.Single(_alerts.Sent)).PossibleGap);
    }

    [Fact]
    public async Task Stops_reading_the_listing_once_discovery_stops()
    {
        _options.MaxItemsPerRun = 1;
        var listing = Enumerable.Range(0, 60).Select(index => Listed($"a{index}", Now.AddMinutes(-index))).ToList();
        var discoverer = new ListDiscoverer(listing);
        var module = new FakeSourceModule(discoverer, new PrefixExtractor());

        await CreateUseCase().ExecuteAsync(NewSource(), module, RunTrigger.Scheduled, Ct);

        Assert.True(discoverer.Yielded < listing.Count, $"Read {discoverer.Yielded} of {listing.Count} items.");
    }

    [Fact]
    public async Task An_unexpected_error_fails_the_run_and_keeps_the_source_state()
    {
        var source = NewSource(watermark: Now.AddDays(-1), state: "old-state");
        var module = new FakeSourceModule(new ThrowingDiscoverer(), new PrefixExtractor());

        var run = await CreateUseCase().ExecuteAsync(source, module, RunTrigger.Scheduled, Ct);

        Assert.Equal(RunStatus.Failed, run.Status);
        Assert.Equal(Now, run.FinishedAt);
        Assert.Contains("Bug.", run.Errors, StringComparison.Ordinal);
        Assert.Equal(RunStatus.Failed, Assert.IsType<CollectionRunAlert>(Assert.Single(_alerts.Sent)).Status);
        Assert.Equal(Now, source.LastCompletedRunStartedAt);
        Assert.Equal(Now.AddDays(-1), source.Watermark);
        Assert.Equal("old-state", source.DiscoveryState);
    }

    [Fact]
    public async Task Warns_when_the_site_layout_seems_to_have_changed()
    {
        string[] slugs = ["a", "b", "c", "d", "e"];
        foreach (var slug in slugs)
        {
            _pages.Serve(Url(slug), PageFetchResult.Fetched("fallback:" + new string('y', 300), new Uri(Url(slug))));
        }

        var listing = slugs.Select(slug => Listed(slug, Now)).ToList();
        await CreateUseCase().ExecuteAsync(NewSource(), Module(listing), RunTrigger.Scheduled, Ct);

        var warning = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("5 fallbacks", warning.Message, StringComparison.Ordinal);
        Assert.True(Assert.Single(_runs.Runs).DegradedContent);
        var alert = Assert.IsType<CollectionRunAlert>(Assert.Single(_alerts.Sent));
        Assert.True(alert.DegradedContent);
        Assert.Equal(5, alert.ExtractionFallbacks);
    }

    [Fact]
    public async Task Logs_during_a_run_carry_the_source_and_the_run()
    {
        var run = await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        var scope = Assert.IsAssignableFrom<IEnumerable<KeyValuePair<string, object?>>>(
            Assert.Single(_logger.Scopes));
        Assert.Contains(new KeyValuePair<string, object?>("Source", "fake"), scope);
        Assert.Contains(new KeyValuePair<string, object?>("RunId", run.Id), scope);
    }

    [Fact]
    public async Task Logs_how_long_the_run_took()
    {
        _pages.OnFetch = _ => _clock.Advance(TimeSpan.FromSeconds(42));

        await CreateUseCase().ExecuteAsync(NewSource(), Module([Listed("a", Now)]), RunTrigger.Scheduled, Ct);

        Assert.Contains(
            _logger.Entries,
            entry => entry.Message.StartsWith("Collection of fake finished", StringComparison.Ordinal)
                && entry.Message.EndsWith("in 00:00:42", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Does_not_warn_when_the_source_extractor_reads_the_articles()
    {
        var listing = new[] { "a", "b", "c", "d", "e" }.Select(slug => Listed(slug, Now)).ToList();

        await CreateUseCase().ExecuteAsync(NewSource(), Module(listing), RunTrigger.Scheduled, Ct);

        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Empty(_alerts.Sent);
    }

    private CollectSource CreateUseCase()
    {
        var options = Options.Create(_options);
        var reader = new ArticleContentReader(_fallback, options, _clock, NullLogger<ArticleContentReader>.Instance);
        var ingestor = new ArticleIngestor(_pages, reader, _articles, _clock);
        var harvester = new SourceHarvester(
            _articles, ingestor, options, Options.Create(new RetentionOptions()), _clock);
        return new CollectSource(harvester, _runs, new FakeUnitOfWork(), _clock, options, _alerts, _logger);
    }

    private static FakeSourceModule Module(
        IReadOnlyList<DiscoveredArticle> articles,
        IReadOnlyList<string>? failures = null,
        IArticleContentExtractor? extractor = null) =>
        new(new ListDiscoverer(articles, failures), extractor ?? new PrefixExtractor());

    private static Source NewSource(DateTimeOffset? watermark = null, string? state = null)
    {
        var source = Source.Register(SourceKey.From("fake"), "Fake");
        if (watermark is not null) source.CompleteRun(watermark.Value, watermark, state);
        return source;
    }

    private static DiscoveredArticle Listed(
        string slug, DateTimeOffset? publishedAt, string host = "news.example", string? title = "Título") =>
        new(Url(slug, host), title, "Lead da matéria.", publishedAt);

    private static string Url(string slug, string host = "news.example") => $"https://{host}/{slug}";
}
