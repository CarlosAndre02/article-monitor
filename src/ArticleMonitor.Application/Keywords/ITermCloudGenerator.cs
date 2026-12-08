using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Application.Keywords;

/// <summary>Asks an LLM for a keyword's term cloud. The answer is validated by the caller.</summary>
public interface ITermCloudGenerator
{
    /// <exception cref="TermCloudGenerationException">The LLM failed or did not answer in time.</exception>
    Task<GeneratedTerms> GenerateAsync(
        KeywordText keyword, KeywordDescription? description, CancellationToken cancellationToken);
}

/// <param name="Model">Provider and model that answered, e.g. "anthropic/claude-haiku-5-5".</param>
public sealed record GeneratedTerms(IReadOnlyList<TermCandidate> Candidates, string Model);

public sealed class TermCloudGenerationException(
    GenerationFailure reason, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public GenerationFailure Reason { get; } = reason;
}
