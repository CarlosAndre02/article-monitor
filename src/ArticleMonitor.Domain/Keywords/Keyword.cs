using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Domain.Keywords;

/// <summary>
/// A topic of interest. Articles are scored against it once its term cloud exists. The cloud is generated
/// outside a request (an LLM takes too long): a pending keyword is due at <see cref="NextAttemptAt"/>, and after
/// <see cref="MaxGenerationAttempts"/> attempts without a cloud it stays failed until a new generation is
/// requested. An attempt counts when it begins, so one whose outcome is lost (a crash, a save that keeps
/// failing) still uses one up. A ready keyword is embedded, then scores the articles in id order: its cursor is
/// the last article scored, for the version of the scoring rule it holds.
/// </summary>
public sealed class Keyword
{
    public const int MaxGenerationAttempts = 5;
    public const int ModelMaxLength = 100;

    // Waits after each attempt but the last: 30 minutes in all, then the keyword fails.
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(8), TimeSpan.FromMinutes(16),
    ];

    private readonly List<KeywordTerm> _terms = [];

    private Keyword(KeywordText text, KeywordDescription? description, DateTimeOffset registeredAt)
    {
        Text = text.Value;
        ComparisonKey = text.ComparisonKey;
        Description = description?.Value;
        Status = KeywordStatus.Pending;
        RegisteredAt = registeredAt;
        NextAttemptAt = registeredAt;
    }

    // Used by EF Core.
    private Keyword()
    {
        Text = null!;
        ComparisonKey = null!;
    }

    public int Id { get; private set; }

    public string Text { get; private set; }

    public string ComparisonKey { get; private set; }

    public string? Description { get; private set; }

    public KeywordStatus Status { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>Empty until the keyword is <see cref="KeywordStatus.Ready"/>.</summary>
    public IReadOnlyList<KeywordTerm> Terms => _terms;

    /// <summary>Attempts begun since the last request; on a ready keyword, the ones it took.</summary>
    public int GenerationAttempts { get; private set; }

    /// <summary>When a pending keyword is due for generation; null otherwise.</summary>
    public DateTimeOffset? NextAttemptAt { get; private set; }

    /// <summary>Why the last attempt failed; null once the cloud exists.</summary>
    public GenerationFailure? FailureReason { get; private set; }

    public DateTimeOffset? CloudGeneratedAt { get; private set; }

    /// <summary>Provider and model that generated the cloud, e.g. "anthropic/claude-haiku-5-5".</summary>
    public string? CloudModel { get; private set; }

    /// <summary>Id of the last article scored for this keyword; 0 before the first.</summary>
    public long ScoredThroughArticleId { get; private set; }

    /// <summary>
    /// The version of the scoring rule its stored scores were computed with; 0 before the first. The rule's version
    /// is given by whoever scores, since it includes their settings.
    /// </summary>
    public int ScoringVersion { get; private set; }

    /// <summary>Its meaning, to compare with the articles'; null until a ready keyword is embedded.</summary>
    public Embedding? Embedding { get; private set; }

    /// <summary>Provider, model and size of the <see cref="Embedding"/>, e.g. "ollama/embeddinggemma@256".</summary>
    public string? EmbeddingModel { get; private set; }

    public static Keyword Register(KeywordText text, KeywordDescription? description, DateTimeOffset registeredAt)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new Keyword(text, description, registeredAt);
    }

    public KeywordText ToText() => KeywordText.From(Text);

    public KeywordDescription? ToDescription() => KeywordDescription.From(Description);

    /// <summary>
    /// Counts an attempt before the LLM is called and schedules the next one in case this one's outcome is
    /// lost. False, failing the keyword, when every attempt was used without a recorded outcome.
    /// </summary>
    public bool TryBeginAttempt(DateTimeOffset startedAt)
    {
        EnsurePending();
        if (GenerationAttempts == MaxGenerationAttempts)
        {
            Fail(GenerationFailure.Unexpected);
            return false;
        }

        GenerationAttempts++;
        NextAttemptAt = startedAt + RetryDelayAfter(GenerationAttempts);
        return true;
    }

    public void CompleteGeneration(TermCloud cloud, string model, DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(model.Length, ModelMaxLength);
        EnsureAttemptBegun();

        _terms.AddRange(cloud.Terms);
        Status = KeywordStatus.Ready;
        NextAttemptAt = null;
        FailureReason = null;
        CloudGeneratedAt = generatedAt;
        CloudModel = model;
        ScoredThroughArticleId = 0;
        ScoringVersion = 0;
    }

    /// <summary>
    /// Records the keyword's embedding. A new one, from another model, means new scores: the scoring rule's version
    /// includes the model, so the scorer restarts the keyword.
    /// </summary>
    public void CompleteEmbedding(Embedding embedding, string model)
    {
        ArgumentNullException.ThrowIfNull(embedding);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(model.Length, ModelMaxLength);
        EnsureReady();

        Embedding = embedding;
        EmbeddingModel = model;
    }

    /// <summary>
    /// Records that every article up to <paramref name="articleId"/> was scored. The cursor never goes back.
    /// </summary>
    public void AdvanceScoring(long articleId)
    {
        EnsureReady();
        if (articleId < ScoredThroughArticleId)
        {
            throw new InvalidOperationException(
                $"Keyword {Id} is scored through article {ScoredThroughArticleId}, not back to {articleId}.");
        }

        ScoredThroughArticleId = articleId;
    }

    /// <summary>
    /// Scores every article again, with <paramref name="version"/>: the stored scores of the older version go with it.
    /// </summary>
    public void RestartScoring(int version)
    {
        EnsureReady();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);

        ScoredThroughArticleId = 0;
        ScoringVersion = version;
    }

    /// <summary>Schedules the next attempt from the failure, or fails the keyword on the last one.</summary>
    public void RecordFailedAttempt(GenerationFailure reason, DateTimeOffset failedAt)
    {
        EnsureAttemptBegun();

        if (GenerationAttempts == MaxGenerationAttempts)
        {
            Fail(reason);
            return;
        }

        FailureReason = reason;
        NextAttemptAt = failedAt + RetryDelayAfter(GenerationAttempts);
    }

    /// <summary>
    /// Makes a pending or failed keyword due now, with a fresh set of attempts. False when the cloud already
    /// exists: generating it again would discard it.
    /// </summary>
    public bool TryRequestGeneration(DateTimeOffset requestedAt)
    {
        if (Status == KeywordStatus.Ready) return false;

        Status = KeywordStatus.Pending;
        GenerationAttempts = 0;
        FailureReason = null;
        NextAttemptAt = requestedAt;
        return true;
    }

    // The last attempt has no retry: its wait only matters when its outcome is lost.
    private static TimeSpan RetryDelayAfter(int attempt) => RetryDelays[Math.Min(attempt, RetryDelays.Length) - 1];

    private void Fail(GenerationFailure reason)
    {
        Status = KeywordStatus.Failed;
        FailureReason = reason;
        NextAttemptAt = null;
    }

    private void EnsureAttemptBegun()
    {
        EnsurePending();
        if (GenerationAttempts == 0)
            throw new InvalidOperationException($"Keyword {Id} has no attempt begun.");
    }

    private void EnsureReady()
    {
        if (Status != KeywordStatus.Ready)
            throw new InvalidOperationException($"Keyword {Id} is {Status}, not ready.");
    }

    private void EnsurePending()
    {
        if (Status != KeywordStatus.Pending)
            throw new InvalidOperationException($"Keyword {Id} is {Status}, not pending.");
    }
}
