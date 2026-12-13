using System.Net;
using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Http;

namespace ArticleMonitor.Sources.Common.Rss;

/// <summary>Downloads and parses one RSS/Atom document through the shared HTTP pipeline.</summary>
internal sealed class FeedReader(IHttpClientFactory httpClientFactory)
{
    /// <summary>Never throws for the feed's own problems: they come back as <see cref="FeedRead.Failure"/>.</summary>
    public async Task<FeedRead> ReadAsync(Uri url, FeedValidators? validators, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(CollectorHttp.ClientName);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            validators?.ApplyTo(request.Headers);

            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotModified) return FeedRead.NotModified;
            if (!response.IsSuccessStatusCode) return FeedRead.Failed(response.StatusCode);

            var xml = await response.Content.ReadAsStringAsync(cancellationToken);
            return FeedRead.Fetched(RssFeedParser.Parse(xml), FeedValidators.From(response));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Network, robots.txt, malformed XML: one feed's failure must not stop the others.
            return FeedRead.Failed(exception.Message);
        }
    }
}

/// <param name="Validators">Null when the feed was not modified or could not be read.</param>
/// <param name="Status">The HTTP status of a failure, when the server answered.</param>
internal sealed record FeedRead(
    IReadOnlyList<DiscoveredArticle> Articles, FeedValidators? Validators, string? Failure, HttpStatusCode? Status)
{
    public static FeedRead NotModified { get; } = new([], Validators: null, Failure: null, Status: null);

    public bool IsNotModified => ReferenceEquals(this, NotModified);

    public bool IsNotFound => Status == HttpStatusCode.NotFound;

    public static FeedRead Fetched(IReadOnlyList<DiscoveredArticle> articles, FeedValidators validators) =>
        new(articles, validators, Failure: null, Status: null);

    public static FeedRead Failed(HttpStatusCode status) => new([], Validators: null, $"HTTP {(int)status}", status);

    public static FeedRead Failed(string reason) => new([], Validators: null, reason, Status: null);
}
