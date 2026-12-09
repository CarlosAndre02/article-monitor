using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Embeddings;

/// <summary>What an article is embedded from. Without lead, the title stands alone.</summary>
public sealed record ArticleText(string Title, string? Lead);

/// <summary>Turns texts into embeddings with the configured model (ADR 0011).</summary>
public interface ITextEmbedder
{
    /// <summary>Provider, model and size, e.g. "ollama/embeddinggemma@256". Stored with every embedding.</summary>
    string Model { get; }

    /// <summary>One embedding per article, in the same order.</summary>
    /// <exception cref="EmbeddingException">The model failed, did not answer in time or answered nonsense.</exception>
    Task<IReadOnlyList<Embedding>> EmbedArticlesAsync(
        IReadOnlyList<ArticleText> articles, CancellationToken cancellationToken);

    /// <summary>A keyword's query, from <see cref="EmbeddingQuery"/>.</summary>
    /// <exception cref="EmbeddingException">The model failed, did not answer in time or answered nonsense.</exception>
    Task<Embedding> EmbedQueryAsync(string query, CancellationToken cancellationToken);
}

public enum EmbeddingFailure
{
    /// <summary>The model could not be reached, or refused the request (e.g. it is not installed).</summary>
    Unavailable,

    Timeout,

    /// <summary>Not one valid embedding per text.</summary>
    InvalidResponse,
}

public sealed class EmbeddingException(EmbeddingFailure reason, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public EmbeddingFailure Reason { get; } = reason;
}
