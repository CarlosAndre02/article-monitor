using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Embeddings;

/// <summary>What the embedding reads of an article.</summary>
public sealed record ArticleToEmbed(long Id, string Title, string? Lead, DateTimeOffset CollectedAt);

public interface IEmbeddingRepository
{
    /// <summary>The ready keywords without an embedding of <paramref name="model"/>, tracked, in id order.</summary>
    Task<IReadOnlyList<Keyword>> ListKeywordsToEmbedAsync(string model, CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> articles above the last one embedded with <paramref name="model"/>, collected at
    /// or after <paramref name="collectedSince"/>, in id order. The articles are embedded in id order, so every one
    /// below the last embedded already has its embedding or is out of the window.
    /// </summary>
    Task<IReadOnlyList<ArticleToEmbed>> ListArticlesToEmbedAsync(
        string model, DateTimeOffset collectedSince, int count, CancellationToken cancellationToken);

    /// <summary>Nothing is saved when the keyword changed or was removed since it was read.</summary>
    Task<SaveKeywordResult> TrySaveKeywordAsync(Keyword keyword, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the embeddings in place of any other of the same articles, together. Nothing is saved when an article
    /// was removed since it was read.
    /// </summary>
    Task<SaveKeywordResult> TrySaveArticlesAsync(
        IReadOnlyCollection<ArticleEmbedding> embeddings, CancellationToken cancellationToken);
}
