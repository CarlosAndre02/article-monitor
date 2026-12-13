using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Sources.Common.Rss;

namespace ArticleMonitor.Sources.InfoMoney;

/// <summary>
/// InfoMoney (www.infomoney.com.br): every section, through its general feed. The feed keeps only its latest 10
/// items, about an hour of news at peak times, so it is read page by page.
/// </summary>
public sealed class InfoMoneySourceModule(IHttpClientFactory httpClientFactory) : ISourceModule
{
    public static SourceDefinition SourceDefinition { get; } =
        new(SourceKey.From("infomoney"), "InfoMoney", "pt-BR", ["www.infomoney.com.br"]);

    public static FeedSource Feed { get; } = new("Geral", new Uri("https://www.infomoney.com.br/feed/"));

    public SourceDefinition Definition => SourceDefinition;

    public IArticleDiscoverer Discoverer { get; } = new PagedRssDiscoverer(httpClientFactory, Feed);

    public IArticleContentExtractor Extractor { get; } = new InfoMoneyArticleExtractor();
}
