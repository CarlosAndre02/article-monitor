using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Scoring;

/// <summary>What the score reads of an article. <c>Content</c> is null for a lead-only article.</summary>
public sealed record ArticleToScore(
    long Id, string Title, string? Lead, string? Content, string Language, DateTimeOffset CollectedAt);

public interface ILexicalScoreRepository
{
    /// <summary>The keywords with a term cloud, tracked, in id order.</summary>
    Task<IReadOnlyList<Keyword>> ListReadyKeywordsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Up to <paramref name="count"/> articles with an id above <paramref name="afterId"/>, collected at or after
    /// <paramref name="collectedSince"/>, in id order.
    /// </summary>
    Task<IReadOnlyList<ArticleToScore>> ListArticlesAsync(
        long afterId, DateTimeOffset collectedSince, int count, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the scores together with the cursors of the tracked keywords. Nothing is saved when a keyword or an
    /// article changed or was removed since it was read.
    /// </summary>
    Task<SaveKeywordResult> TrySaveAsync(
        IReadOnlyCollection<ArticleKeywordScore> scores, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the scores of a keyword whose scoring was restarted, together with its new cursor. Nothing is saved
    /// when the keyword changed or was removed since it was read.
    /// </summary>
    Task<SaveKeywordResult> TryRestartAsync(Keyword keyword, CancellationToken cancellationToken);
}
