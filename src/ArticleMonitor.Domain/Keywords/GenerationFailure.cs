namespace ArticleMonitor.Domain.Keywords;

/// <summary>Why a term cloud generation attempt failed.</summary>
public enum GenerationFailure
{
    /// <summary>The LLM answered, but not with a valid cloud.</summary>
    InvalidResponse,

    /// <summary>The LLM could not be reached or answered with an error.</summary>
    ProviderUnavailable,

    /// <summary>The LLM did not answer in time.</summary>
    Timeout,

    /// <summary>Any other error, or an attempt whose outcome was lost.</summary>
    Unexpected,
}
