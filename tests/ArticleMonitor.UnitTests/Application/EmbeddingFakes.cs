using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.UnitTests.Application;

/// <summary>
/// Embeddings with a chosen similarity: a keyword points along one axis, an article at a chosen angle.
/// </summary>
internal static class Vectors
{
    public static Embedding Keyword { get; } = WithSimilarity(1);

    /// <summary>An embedding whose similarity with <see cref="Keyword"/> is <paramref name="similarity"/>.</summary>
    public static Embedding WithSimilarity(double similarity)
    {
        var values = new float[Embedding.Dimensions];
        values[0] = (float)similarity;
        values[1] = (float)Math.Sqrt(1 - (similarity * similarity));
        return Embedding.From(values);
    }
}

/// <summary>
/// Records what it is asked to embed. Fails every call while <see cref="Failure"/> is set, and only the articles while
/// <see cref="ArticleFailure"/> is.
/// </summary>
internal sealed class FakeTextEmbedder : ITextEmbedder
{
    public const string FakeModel = "fake/embedder@256";

    public string Model { get; set; } = FakeModel;

    public EmbeddingFailure? Failure { get; set; }

    public EmbeddingFailure? ArticleFailure { get; set; }

    public List<IReadOnlyList<ArticleText>> ArticleBatches { get; } = [];

    public List<string> Queries { get; } = [];

    public Task<IReadOnlyList<Embedding>> EmbedArticlesAsync(
        IReadOnlyList<ArticleText> articles, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        if (ArticleFailure is { } reason) throw new EmbeddingException(reason, "The fake model fails on articles.");

        ArticleBatches.Add(articles);
        return Task.FromResult<IReadOnlyList<Embedding>>([.. articles.Select(_ => Vectors.WithSimilarity(0.3))]);
    }

    public Task<Embedding> EmbedQueryAsync(string query, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        Queries.Add(query);
        return Task.FromResult(Vectors.Keyword);
    }

    private void ThrowIfFailing()
    {
        if (Failure is { } reason) throw new EmbeddingException(reason, "The fake model is off.");
    }
}

/// <summary>
/// Keywords, articles and embeddings in memory. A keyword read again gets the embedding last saved, as a new database
/// read would: an embedding that was not saved leaves no trace.
/// </summary>
internal sealed class InMemoryEmbeddingRepository : IEmbeddingRepository
{
    private readonly List<Keyword> _keywords = [];
    private readonly Dictionary<int, (Embedding? Embedding, string? Model)> _saved = [];

    public List<ArticleToEmbed> Articles { get; } = [];

    public Dictionary<long, ArticleEmbedding> Embeddings { get; } = [];

    /// <summary>Decides each save; by default every save succeeds.</summary>
    public Func<SaveKeywordResult> OnSave { get; set; } = () => SaveKeywordResult.Saved;

    public Keyword Add(Keyword keyword)
    {
        typeof(Keyword).GetProperty(nameof(Keyword.Id))!.SetValue(keyword, _keywords.Count + 1);
        _keywords.Add(keyword);
        _saved[keyword.Id] = (keyword.Embedding, keyword.EmbeddingModel);
        return keyword;
    }

    public Task<IReadOnlyList<Keyword>> ListKeywordsToEmbedAsync(string model, CancellationToken cancellationToken)
    {
        foreach (var keyword in _keywords) Reload(keyword);
        return Task.FromResult<IReadOnlyList<Keyword>>(
        [
            .. _keywords
                .Where(keyword => keyword.Status == KeywordStatus.Ready && keyword.EmbeddingModel != model)
                .OrderBy(keyword => keyword.Id),
        ]);
    }

    public Task<IReadOnlyList<ArticleToEmbed>> ListArticlesToEmbedAsync(
        string model, DateTimeOffset collectedSince, int count, CancellationToken cancellationToken)
    {
        var lastEmbedded = Embeddings.Values
            .Where(embedding => embedding.Model == model)
            .Select(embedding => embedding.ArticleId)
            .DefaultIfEmpty()
            .Max();

        return Task.FromResult<IReadOnlyList<ArticleToEmbed>>(
        [
            .. Articles
                .Where(article => article.Id > lastEmbedded && article.CollectedAt >= collectedSince)
                .OrderBy(article => article.Id)
                .Take(count),
        ]);
    }

    public Task<SaveKeywordResult> TrySaveKeywordAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        var result = OnSave();
        if (result == SaveKeywordResult.Saved) _saved[keyword.Id] = (keyword.Embedding, keyword.EmbeddingModel);
        return Task.FromResult(result);
    }

    public Task<SaveKeywordResult> TrySaveArticlesAsync(
        IReadOnlyCollection<ArticleEmbedding> embeddings, CancellationToken cancellationToken)
    {
        var result = OnSave();
        if (result == SaveKeywordResult.Saved)
        {
            foreach (var embedding in embeddings) Embeddings[embedding.ArticleId] = embedding;
        }

        return Task.FromResult(result);
    }

    private void Reload(Keyword keyword)
    {
        var (embedding, model) = _saved[keyword.Id];
        typeof(Keyword).GetProperty(nameof(Keyword.Embedding))!.SetValue(keyword, embedding);
        typeof(Keyword).GetProperty(nameof(Keyword.EmbeddingModel))!.SetValue(keyword, model);
    }
}
