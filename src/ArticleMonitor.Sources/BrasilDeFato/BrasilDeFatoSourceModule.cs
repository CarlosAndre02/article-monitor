using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Extraction;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.BrasilDeFato;

/// <summary>Brasil de Fato (www.brasildefato.com.br): every section, through its general RSS feed. Its section feeds only list comments.</summary>
public sealed class BrasilDeFatoSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("brasil-de-fato"), "Brasil de Fato", "pt-BR", ["www.brasildefato.com.br"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Geral", new Uri("https://www.brasildefato.com.br/feed/")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds);

    // The generic extractor reads these pages without boilerplate, so a specific one would add nothing.
    public IArticleContentExtractor Extractor { get; } = new ReadabilityExtractor();
}
