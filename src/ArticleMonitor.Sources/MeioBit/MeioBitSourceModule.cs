using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Extraction;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.MeioBit;

/// <summary>Meio Bit (meiobit.com): technology, science and games, through its general RSS feed.</summary>
public sealed class MeioBitSourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("meio-bit"), "Meio Bit", "pt-BR", ["meiobit.com"]);

    public static IReadOnlyList<FeedSource> Feeds { get; } =
    [
        new("Geral", new Uri("https://meiobit.com/feed/")),
    ];

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new RssDiscoverer(httpClientFactory, Feeds);

    // The generic extractor reads these pages without boilerplate, so a specific one would add nothing.
    public IArticleContentExtractor Extractor { get; } = new ReadabilityExtractor();
}
