namespace ArticleMonitor.Domain.Keywords;

public enum KeywordStatus
{
    /// <summary>Registered; its term cloud is not generated yet, so it matches no article.</summary>
    Pending,

    /// <summary>Its term cloud exists.</summary>
    Ready,

    /// <summary>Every generation attempt failed; waits for a new request.</summary>
    Failed,
}
