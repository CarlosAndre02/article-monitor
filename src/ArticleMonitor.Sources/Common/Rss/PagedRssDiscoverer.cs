using System.Runtime.CompilerServices;
using ArticleMonitor.Application.Discovery;

namespace ArticleMonitor.Sources.Common.Rss;

/// <summary>
/// Lists the articles of a feed that keeps only its latest items and pages through the rest with
/// <c>?paged=N</c> (WordPress), newest first. A page is only requested when the consumer asks for more, so the
/// core's stop policy decides how far back to go.
/// </summary>
/// <remarks>
/// Only the first page is requested conditionally: when it is unchanged, nothing is new, and the run costs one
/// request. An item pushed to the next page by a newer one shows up twice and is skipped; an item pulled back by a
/// removed one can be missed, which is rare.
/// </remarks>
public sealed class PagedRssDiscoverer : IArticleDiscoverer
{
    /// <summary>A safety stop, far beyond what the stop policy reads in a run.</summary>
    public const int DefaultMaxPages = 100;

    private const string PageParameter = "paged";

    private readonly FeedReader _reader;
    private readonly FeedSource _feed;
    private readonly Func<DiscoveredArticle, bool> _isArticle;
    private readonly int _maxPages;

    public PagedRssDiscoverer(
        IHttpClientFactory httpClientFactory,
        FeedSource feed,
        Func<DiscoveredArticle, bool>? isArticle = null,
        int maxPages = DefaultMaxPages)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(feed);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPages, 1);

        _reader = new FeedReader(httpClientFactory);
        _feed = feed;
        _isArticle = isArticle ?? (_ => true);
        _maxPages = maxPages;
    }

    public async IAsyncEnumerable<DiscoveredArticle> DiscoverAsync(
        DiscoveryContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var state = RssDiscoveryState.Parse(context.PreviousState);
        var page = await _reader.ReadAsync(_feed.Url, state.For(_feed.Url), cancellationToken);
        if (page.Failure is not null)
        {
            ReportFailure(context, 1, page.Failure);
            yield break;
        }

        if (page.IsNotModified) yield break;

        // Saved before the first item: the consumer may stop at any of them, and nothing after a yield would run.
        state.Update(_feed.Url, page.Validators!);
        context.SaveState(state.Serialize());

        var listed = new HashSet<string>(StringComparer.Ordinal);
        for (var number = 1; ; number++)
        {
            // A page with nothing new (empty, or the site ignoring the page number) is the end of the feed.
            var fresh = page.Articles.Where(article => listed.Add(article.Url)).ToList();
            if (fresh.Count == 0) yield break;

            foreach (var article in fresh.Where(_isArticle).OrderByDescending(article => article.PublishedAt))
            {
                yield return article;
            }

            if (number == _maxPages) yield break;

            page = await _reader.ReadAsync(PageUrl(number + 1), validators: null, cancellationToken);
            if (page.IsNotFound) yield break;
            if (page.Failure is not null)
            {
                // The pages left unread must be read next time, so the first one must not answer 304.
                context.SaveState(context.PreviousState);
                ReportFailure(context, number + 1, page.Failure);
                yield break;
            }
        }
    }

    private Uri PageUrl(int number)
    {
        var query = _feed.Url.Query.TrimStart('?');
        var page = $"{PageParameter}={number}";
        return new UriBuilder(_feed.Url) { Query = query.Length == 0 ? page : $"{query}&{page}" }.Uri;
    }

    private void ReportFailure(DiscoveryContext context, int number, string failure) =>
        context.ReportFailure($"Feed {_feed.Label} ({_feed.Url}), page {number}: {failure}");
}
