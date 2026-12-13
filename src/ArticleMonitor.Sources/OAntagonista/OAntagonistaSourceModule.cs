using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.OAntagonista;

/// <summary>
/// O Antagonista (oantagonista.com.br): its news and analysis, through the general feed. The feed keeps only its
/// latest 15 items, under two hours of publishing, so it is read page by page.
/// </summary>
public sealed class OAntagonistaSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("o-antagonista"), "O Antagonista", "pt-BR", ["oantagonista.com.br"]);

    public static FeedSource Feed { get; } = new("Geral", new Uri("https://oantagonista.com.br/feed/"));

    // "Lado OA" is a stream of curiosities and travel and consumer stories, most of the feed; the video pages are
    // a short summary of a show, whose subject also comes out as an article.
    private static readonly string[] NonArticlePrefixes = ["/ladooa/", "/videos/"];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new PagedRssDiscoverer(httpClientFactory, Feed, IsArticle);

    public IArticleContentExtractor Extractor { get; } = new OAntagonistaArticleExtractor();

    private static bool IsArticle(DiscoveredArticle item) =>
        !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)
        || !NonArticlePrefixes.Any(
            prefix => url.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
