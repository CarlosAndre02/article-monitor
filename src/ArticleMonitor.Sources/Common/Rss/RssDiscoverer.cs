using System.Runtime.CompilerServices;
using ArticleMonitor.Application.Discovery;

namespace ArticleMonitor.Sources.Common.Rss;

public sealed record FeedSource(string Label, Uri Url);

/// <summary>
/// Lists the articles of one or more RSS/Atom feeds, newest first.
/// Feeds are small and unpaginated, so all of them are read before yielding: that is what makes a
/// newest-first order across feeds possible.
/// Items the source lists but are not articles (e.g. live coverage) are left out by <c>isArticle</c>.
/// </summary>
public sealed class RssDiscoverer : IArticleDiscoverer
{
    private readonly FeedReader _reader;
    private readonly IReadOnlyList<FeedSource> _feeds;
    private readonly Func<DiscoveredArticle, bool> _isArticle;

    public RssDiscoverer(
        IHttpClientFactory httpClientFactory,
        IReadOnlyList<FeedSource> feeds,
        Func<DiscoveredArticle, bool>? isArticle = null)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);
        ArgumentNullException.ThrowIfNull(feeds);
        if (feeds.Count == 0) throw new ArgumentException("At least one feed is required.", nameof(feeds));

        _reader = new FeedReader(httpClientFactory);
        _feeds = feeds;
        _isArticle = isArticle ?? (_ => true);
    }

    public async IAsyncEnumerable<DiscoveredArticle> DiscoverAsync(
        DiscoveryContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var state = RssDiscoveryState.Parse(context.PreviousState);
        var articles = new List<DiscoveredArticle>();
        foreach (var feed in _feeds)
        {
            var read = await _reader.ReadAsync(feed.Url, state.For(feed.Url), cancellationToken);
            if (read.Failure is not null)
            {
                context.ReportFailure($"Feed {feed.Label} ({feed.Url}): {read.Failure}");
                continue;
            }

            articles.AddRange(read.Articles.Where(_isArticle));
            if (read.Validators is not null) state.Update(feed.Url, read.Validators);
        }

        context.SaveState(state.Serialize());
        foreach (var article in articles.OrderByDescending(article => article.PublishedAt))
        {
            yield return article;
        }
    }
}
