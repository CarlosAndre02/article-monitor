using System.Text.Json;
using Anthropic.Exceptions;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp.Models.Exceptions;

namespace ArticleMonitor.Infrastructure.Llm;

/// <summary>
/// Asks the configured LLM for a term cloud, with the answer constrained to a JSON schema. Validating the terms
/// is up to the caller: even a schema-constrained model may return weights out of range or empty terms.
/// </summary>
internal sealed class TermCloudGenerator(IChatClient chat, IOptions<LlmOptions> options, TimeProvider clock)
    : ITermCloudGenerator
{
    // Room for the model's reasoning on top of the ~600 tokens of a cloud.
    private const int MaxOutputTokens = 8000;

    private static readonly ChatOptions ChatOptions = new() { MaxOutputTokens = MaxOutputTokens };

    public async Task<GeneratedTerms> GenerateAsync(
        KeywordText keyword, KeywordDescription? description, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        var settings = options.Value;

        using var timeout = new CancellationTokenSource(settings.Timeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            var response = await chat.GetResponseAsync<TermCloudAnswer>(
                TermCloudPrompt.For(keyword, description),
                ChatOptions.Clone(),
                useJsonSchemaResponseFormat: true,
                linked.Token);

            return response.TryGetResult(out var answer)
                ? new GeneratedTerms(TermCloudPrompt.ToCandidates(answer), settings.ModelLabel)
                : throw Failure(GenerationFailure.InvalidResponse, "The answer is not the requested JSON.");
        }
        // Also a timeout of the provider's own client, which does not cancel the token passed in.
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Failure(GenerationFailure.Timeout, "The LLM did not answer in time.", exception);
        }
        catch (JsonException exception)
        {
            throw Failure(GenerationFailure.InvalidResponse, "The answer is not the requested JSON.", exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or OllamaException or AnthropicException)
        {
            throw Failure(GenerationFailure.ProviderUnavailable, exception.Message, exception);
        }
    }

    private static TermCloudGenerationException Failure(
        GenerationFailure reason, string message, Exception? innerException = null) =>
        new(reason, message, innerException);
}
