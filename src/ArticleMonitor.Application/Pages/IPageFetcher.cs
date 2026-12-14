using System.Diagnostics.CodeAnalysis;

namespace ArticleMonitor.Application.Pages;

/// <summary>Downloads article pages through the shared HTTP pipeline.</summary>
public interface IPageFetcher
{
    Task<PageFetchResult> FetchAsync(Uri url, CancellationToken cancellationToken);
}

public enum PageFetchStatus
{
    Fetched,
    BlockedByRobots,
    Failed,
}

public sealed record PageFetchResult
{
    private PageFetchResult(PageFetchStatus status, string? html, Uri? finalUrl, string? error)
    {
        Status = status;
        Html = html;
        FinalUrl = finalUrl;
        Error = error;
    }

    public PageFetchStatus Status { get; }

    public string? Html { get; }

    /// <summary>Where the page was read from, after the redirects; not always the URL asked for.</summary>
    public Uri? FinalUrl { get; }

    public string? Error { get; }

    [MemberNotNullWhen(true, nameof(Html), nameof(FinalUrl))]
    public bool IsFetched => Status == PageFetchStatus.Fetched;

    public static PageFetchResult Fetched(string html, Uri finalUrl) =>
        new(PageFetchStatus.Fetched, html, finalUrl, error: null);

    public static PageFetchResult Blocked() =>
        new(PageFetchStatus.BlockedByRobots, html: null, finalUrl: null, error: null);

    public static PageFetchResult Failed(string error) =>
        new(PageFetchStatus.Failed, html: null, finalUrl: null, error);
}
