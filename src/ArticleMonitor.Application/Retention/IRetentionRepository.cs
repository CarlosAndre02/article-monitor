namespace ArticleMonitor.Application.Retention;

/// <summary>Which articles lose their text and embedding (see <see cref="ArticleRetention"/>).</summary>
/// <param name="ContentCutoff">Articles collected before it expire, unless relevant.</param>
/// <param name="RelevantContentCutoff">Articles collected before it expire, relevant or not.</param>
/// <param name="MinRelevance">A score with this relevance or more makes the article relevant.</param>
/// <param name="ThroughArticleId">Only articles up to this id, the ones every keyword has scored, are judged.</param>
public sealed record ExpiryCriteria(
    DateTimeOffset ContentCutoff,
    DateTimeOffset RelevantContentCutoff,
    decimal MinRelevance,
    long ThroughArticleId);

public interface IRetentionRepository
{
    /// <summary>
    /// Removes the text and embedding of up to <paramref name="count"/> articles not expired yet that meet the
    /// <paramref name="criteria"/>, and marks them expired, together. Returns how many expired.
    /// </summary>
    Task<int> ExpireAsync(ExpiryCriteria criteria, int count, CancellationToken cancellationToken);

    /// <summary>
    /// Removes up to <paramref name="count"/> expired articles collected before <paramref name="collectedBefore"/>,
    /// with everything derived from them. Returns how many were removed.
    /// </summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset collectedBefore, int count, CancellationToken cancellationToken);

    /// <summary>Gives back the room the removed texts left in the articles' pages.</summary>
    Task CompactAsync(CancellationToken cancellationToken);
}
