using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.BbcBrasil;

/// <summary>BBC News Brasil (www.bbc.com/portuguese): every section, through its single general RSS feed.</summary>
public sealed class BbcBrasilSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("bbc-brasil"), "BBC News Brasil", "pt-BR", ["www.bbc.com"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Geral", new Uri("https://feeds.bbci.co.uk/portuguese/rss.xml")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds, IsArticle);

    public IArticleContentExtractor Extractor { get; } = new BbcBrasilArticleExtractor();

    // www.bbc.com hosts every BBC language service: only the Brazilian service's pages belong to this source.
    private const string ServicePath = "/portuguese/";

    // Video pages are a player and a short description, without the article body the extractor reads: each one fell
    // back to the generic extractor and counted toward the degraded content alert.
    private const string VideoPath = "/portuguese/watch/";

    private static bool IsArticle(DiscoveredArticle item) =>
        !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)
        || (url.AbsolutePath.StartsWith(ServicePath, StringComparison.Ordinal)
            && !url.AbsolutePath.StartsWith(VideoPath, StringComparison.Ordinal));
}
