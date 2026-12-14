using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ArticleMonitor.Application.Discovery;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Pages;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Domain.Sources;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.IntegrationTests.Collection;

internal sealed class FakeModule : ISourceModule, IArticleDiscoverer, IArticleContentExtractor
{
    public static readonly SourceKey Key = SourceKey.From("fake");

    public SourceDefinition Definition { get; } = new(Key, "Fake", "pt-BR", ["news.example"]);

    public IArticleDiscoverer Discoverer => this;

    public IArticleContentExtractor Extractor => this;

    public IReadOnlyList<DiscoveredArticle> Listing { get; set; } = [];

    public async IAsyncEnumerable<DiscoveredArticle> DiscoverAsync(
        DiscoveryContext context, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        context.SaveState("{\"cursor\":1}");
        foreach (var article in Listing)
        {
            await Task.Yield();
            yield return article;
        }
    }

    public ExtractionResult Extract(string html, Uri pageUrl) => ExtractionResult.Succeeded(html);
}

internal sealed class FakePages : IPageFetcher
{
    public Task<PageFetchResult> FetchAsync(Uri url, CancellationToken cancellationToken) =>
        Task.FromResult(PageFetchResult.Fetched(ArticleText(url), url));

    public static string ArticleText(Uri url) =>
        $"Texto completo da matéria {url.AbsolutePath}. " + new string('x', 250);
}

internal sealed class NoFallback : IFallbackContentExtractor
{
    public ExtractionResult Extract(string html, Uri pageUrl) => ExtractionResult.Failed("No fallback in tests.");
}

/// <summary>The messages logged by any class of the application, kept to be asserted.</summary>
internal sealed class RecordedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _messages = new();

    public IReadOnlyCollection<string> Messages => _messages;

    public ILogger CreateLogger(string categoryName) => new Logger(_messages);

    public void Dispose()
    {
    }

    private sealed class Logger(ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            messages.Enqueue(formatter(state, exception));
    }
}
