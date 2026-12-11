using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.UnitTests.Application;

/// <summary>
/// Keywords, articles and scores in memory. A keyword read again gets the cursor last saved, as a new database
/// read would: a batch that was not saved leaves no trace.
/// </summary>
internal sealed class InMemoryScoreRepository : IScoreRepository
{
    private readonly List<Keyword> _keywords = [];
    private readonly Dictionary<int, (long Cursor, int Version)> _saved = [];

    public List<ArticleToScore> Articles { get; } = [];

    public List<ArticleKeywordScore> Scores { get; } = [];

    /// <summary>Decides each save; by default every save succeeds.</summary>
    public Func<SaveKeywordResult> OnSave { get; set; } = () => SaveKeywordResult.Saved;

    public Keyword Add(Keyword keyword)
    {
        Set(keyword, nameof(Keyword.Id), _keywords.Count + 1);
        _keywords.Add(keyword);
        Commit(keyword);
        return keyword;
    }

    /// <summary>As if the keyword had been scored by another version of the algorithm.</summary>
    public void ScoredWithVersion(Keyword keyword, int version)
    {
        Set(keyword, nameof(Keyword.ScoringVersion), version);
        Commit(keyword);
    }

    public Task<IReadOnlyList<Keyword>> ListReadyKeywordsAsync(CancellationToken cancellationToken)
    {
        foreach (var keyword in _keywords) Reload(keyword);
        return Task.FromResult<IReadOnlyList<Keyword>>(
            [.. _keywords.Where(keyword => keyword.Status == KeywordStatus.Ready).OrderBy(keyword => keyword.Id)]);
    }

    /// <summary>
    /// The embedding model and the expired articles are the database's concern: an article here has the rule's
    /// embedding or none, and is not expired.
    /// </summary>
    public Task<IReadOnlyList<ArticleToScore>> ListArticlesAsync(
        long afterId,
        int count,
        string embeddingModel,
        CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ArticleToScore>>(
        [
            .. Articles
                .Where(article => article.Id > afterId)
                .OrderBy(article => article.Id)
                .Take(count),
        ]);

    public Task<SaveKeywordResult> TrySaveAsync(
        IReadOnlyCollection<ArticleKeywordScore> scores, CancellationToken cancellationToken)
    {
        var result = OnSave();
        if (result == SaveKeywordResult.Saved)
        {
            Scores.AddRange(scores);
            foreach (var keyword in _keywords) Commit(keyword);
        }

        return Task.FromResult(result);
    }

    public Task<SaveKeywordResult> TryRestartAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        var result = OnSave();
        if (result == SaveKeywordResult.Saved)
        {
            Scores.RemoveAll(score => score.KeywordId == keyword.Id);
            Commit(keyword);
        }

        return Task.FromResult(result);
    }

    private void Commit(Keyword keyword) =>
        _saved[keyword.Id] = (keyword.ScoredThroughArticleId, keyword.ScoringVersion);

    private void Reload(Keyword keyword)
    {
        var (cursor, version) = _saved[keyword.Id];
        Set(keyword, nameof(Keyword.ScoredThroughArticleId), cursor);
        Set(keyword, nameof(Keyword.ScoringVersion), version);
    }

    private static void Set(Keyword keyword, string property, object value) =>
        typeof(Keyword).GetProperty(property)!.SetValue(keyword, value);
}

/// <summary>Counts what the real analyzer is asked to analyze.</summary>
internal sealed class CountingAnalyzer(ITextAnalyzer analyzer) : ITextAnalyzer
{
    public List<string> Analyzed { get; } = [];

    public IReadOnlyList<string> Analyze(string text, string language)
    {
        Analyzed.Add(text);
        return analyzer.Analyze(text, language);
    }
}
