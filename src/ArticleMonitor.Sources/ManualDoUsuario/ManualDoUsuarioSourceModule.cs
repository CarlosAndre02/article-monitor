using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Extraction;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.ManualDoUsuario;

/// <summary>Manual do Usuário (manualdousuario.net): technology, through its general RSS feed.</summary>
public sealed class ManualDoUsuarioSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("manual-do-usuario"), "Manual do Usuário", "pt-BR", ["manualdousuario.net"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Geral", new Uri("https://manualdousuario.net/feed/")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds);

    // The generic extractor reads these pages without boilerplate, so a specific one would add nothing.
    public IArticleContentExtractor Extractor { get; } = new ReadabilityExtractor();
}
