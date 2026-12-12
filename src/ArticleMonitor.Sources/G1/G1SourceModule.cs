using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.G1;

/// <summary>
/// Globo news: G1 (g1.globo.com) politics, economy and technology sections and ge (ge.globo.com, Globo's sports
/// site) football and combat sports, discovered through their RSS feeds. Both sites share the article page layout,
/// so one extractor reads both.
/// </summary>
public sealed class G1SourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("g1"), "G1", "pt-BR", ["g1.globo.com", "ge.globo.com"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Política", new Uri("https://g1.globo.com/rss/g1/politica/")),
        new("Economia", new Uri("https://g1.globo.com/rss/g1/economia/")),
        new("Tecnologia", new Uri("https://g1.globo.com/rss/g1/tecnologia/")),
        new("Futebol", new Uri("https://ge.globo.com/rss/ge/futebol/")),
        new("Combate", new Uri("https://ge.globo.com/rss/ge/combate/")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds, IsArticle);

    public IArticleContentExtractor Extractor { get; } = new G1ArticleExtractor();

    // Live coverage (/ao-vivo/) is a stream of short posts, without an article body, that keeps growing after it is
    // collected; ge's match pages (/jogo/) are a scoreboard with play-by-play. The story either covers is also
    // published as regular articles.
    private static readonly string[] NonArticleSegments = ["/ao-vivo/", "/jogo/"];

    private static bool IsArticle(DiscoveredArticle item) =>
        !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)
        || !NonArticleSegments.Any(segment => url.AbsolutePath.Contains(segment, StringComparison.OrdinalIgnoreCase));
}
