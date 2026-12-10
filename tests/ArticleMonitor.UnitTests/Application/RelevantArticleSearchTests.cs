using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Search;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.UnitTests.Application;

public class RelevantArticleSearchTests
{
    private const int KeywordId = 7;
    private const decimal DefaultMin = 0.6m;

    private readonly FakeKeywordQueries _keywords = new();
    private readonly FakeRelevantArticleQueries _articles = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_unknown_keyword_is_not_found()
    {
        Assert.IsType<SearchResult.KeywordNotFound>(await Search().SearchAsync(KeywordId, null, null, 5, Ct));
        Assert.Empty(_articles.Asked);
    }

    [Theory]
    [InlineData(KeywordStatus.Pending)]
    [InlineData(KeywordStatus.Failed)]
    public async Task A_keyword_without_a_cloud_is_not_ready(KeywordStatus status)
    {
        _keywords.Status = status;

        Assert.IsType<SearchResult.KeywordNotReady>(await Search().SearchAsync(KeywordId, null, null, 5, Ct));
        Assert.Empty(_articles.Asked);
    }

    [Fact]
    public async Task A_ready_keyword_lists_its_articles_with_the_threshold_asked_for()
    {
        _keywords.Status = KeywordStatus.Ready;

        var found = Assert.IsType<SearchResult.Found>(await Search().SearchAsync(KeywordId, 0.8m, 100, 5, Ct));

        Assert.Equal(("Selic", 0.8m), (found.Keyword, found.MinRelevance));
        Assert.Same(_articles.Page, found.Page);
        Assert.Equal([(KeywordId, 0.8m, (long?)100, 5)], _articles.Asked);
    }

    [Fact]
    public async Task Without_a_threshold_the_default_applies()
    {
        _keywords.Status = KeywordStatus.Ready;

        var found = Assert.IsType<SearchResult.Found>(await Search().SearchAsync(KeywordId, null, null, 5, Ct));

        Assert.Equal(DefaultMin, found.MinRelevance);
        Assert.Equal(DefaultMin, _articles.Asked.Single().Min);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public async Task A_threshold_out_of_range_is_a_bug_of_the_caller(double min) =>
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Search().SearchAsync(KeywordId, (decimal)min, null, 5, Ct));

    private RelevantArticleSearch Search() =>
        new(_keywords, _articles, Options.Create(new SearchOptions { DefaultMinRelevance = DefaultMin }));

    private sealed class FakeKeywordQueries : IKeywordQueries
    {
        /// <summary>The status of the keyword <see cref="KeywordId"/>; null when it does not exist.</summary>
        public KeywordStatus? Status { get; set; }

        public Task<KeywordPage> ListAsync(
            int? afterId, int limit, string? keyPrefix, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<KeywordDetails?> FindAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(id == KeywordId && Status is { } status
                ? new KeywordDetails(new(id, "Selic", null, status, default), [], 1, null, null, null)
                : null);
    }

    private sealed class FakeRelevantArticleQueries : IRelevantArticleQueries
    {
        public RelevantArticlePage Page { get; } = new([], null);

        public List<(int KeywordId, decimal Min, long? Before, int Limit)> Asked { get; } = [];

        public Task<RelevantArticlePage> ListAsync(
            int keywordId,
            decimal minRelevance,
            long? beforeArticleId,
            int limit,
            CancellationToken cancellationToken)
        {
            Asked.Add((keywordId, minRelevance, beforeArticleId, limit));
            return Task.FromResult(Page);
        }

        public Task<IReadOnlyList<RelevantArticle>> ListAfterAsync(
            int keywordId, decimal minRelevance, long afterArticleId, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<RelevantArticle>> ListMostRelevantAsync(
            int keywordId, decimal minRelevance, long throughId, int limit, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
