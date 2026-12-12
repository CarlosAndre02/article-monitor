using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Extraction;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.AgenciaPublica;

/// <summary>Agência Pública (apublica.org): its reporting, through the general RSS feed.</summary>
public sealed class AgenciaPublicaSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("agencia-publica"), "Agência Pública", "pt-BR", ["apublica.org"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Geral", new Uri("https://apublica.org/feed/")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds, IsArticle);

    // The generic extractor reads these pages without boilerplate, so a specific one would add nothing.
    public IArticleContentExtractor Extractor { get; } = new ReadabilityExtractor();

    // Podcast episodes share the feed: their page is a player with show notes, not an article.
    private static bool IsArticle(DiscoveredArticle item) =>
        !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)
        || !url.AbsolutePath.StartsWith("/podcast/", StringComparison.OrdinalIgnoreCase);
}
