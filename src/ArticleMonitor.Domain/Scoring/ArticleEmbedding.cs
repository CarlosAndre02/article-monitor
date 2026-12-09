namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The embedding of an article's title and lead, with the model that made it. Apart from the article, so it can be
/// dropped (retention) or made again (another model) without touching the article.
/// </summary>
public sealed class ArticleEmbedding
{
    public const int ModelMaxLength = 100;

    private ArticleEmbedding(long articleId, Embedding vector, string model)
    {
        ArticleId = articleId;
        Vector = vector;
        Model = model;
    }

    // Used by EF Core.
    private ArticleEmbedding()
    {
        Vector = null!;
        Model = null!;
    }

    public long ArticleId { get; private set; }

    public Embedding Vector { get; private set; }

    /// <summary>Provider, model and size, e.g. "ollama/embeddinggemma@256".</summary>
    public string Model { get; private set; }

    public static ArticleEmbedding Record(long articleId, Embedding vector, string model)
    {
        ArgumentNullException.ThrowIfNull(vector);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(model.Length, ModelMaxLength);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(articleId);

        return new ArticleEmbedding(articleId, vector, model);
    }
}
