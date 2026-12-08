using Anthropic;
using ArticleMonitor.Application.Keywords;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace ArticleMonitor.Infrastructure.Llm;

public static class LlmDependencyInjection
{
    private const string OllamaHttpClientName = "ollama";

    // Local models ship with sampling tuned for chat (Gemma: 1.0); at that temperature a small model picks unlikely
    // words, which in a cloud become invented terms. Claude keeps its default: Haiku 5.5 rejects any other value.
    private const float LocalTemperature = 0.2f;

    /// <summary>The LLM behind <see cref="ITermCloudGenerator"/>. Needs the <c>Llm</c> configuration.</summary>
    public static IServiceCollection AddLlm(this IServiceCollection services)
    {
        services.AddOptions<LlmOptions>()
            .BindConfiguration(LlmOptions.SectionName)
            .Configure<IConfiguration>((options, configuration) =>
                options.AnthropicApiKey = configuration[LlmOptions.AnthropicApiKeyName])
            .ValidateDataAnnotations()
            // Fails the start instead of every generation, which would spend each keyword's attempts.
            .Validate(
                options => options.Provider != LlmProvider.Anthropic
                    || !string.IsNullOrWhiteSpace(options.AnthropicApiKey),
                $"Llm:Provider is Anthropic, but {LlmOptions.AnthropicApiKeyName} is not set "
                + "(user-secrets or environment variable).")
            .ValidateOnStart();

        // The generator's own timeout governs; HttpClient's 100-second default would cut a slow CPU model short.
        services.AddHttpClient(OllamaHttpClientName, (provider, client) =>
        {
            client.BaseAddress = provider.GetRequiredService<IOptions<LlmOptions>>().Value.OllamaEndpoint;
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(CreateChatClient);
        services.AddSingleton<ITermCloudGenerator, TermCloudGenerator>();
        return services;
    }

    private static IChatClient CreateChatClient(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<LlmOptions>>().Value;
        IChatClient client = options.Provider switch
        {
            LlmProvider.Ollama => CreateOllamaClient(services, options),
            // Retries come from the SDK: two on transient errors.
            LlmProvider.Anthropic =>
                new AnthropicClient { ApiKey = options.AnthropicApiKey }.AsIChatClient(options.Model),
            _ => throw new InvalidOperationException($"Unknown LLM provider '{options.Provider}'."),
        };

        return client.AsBuilder()
            .ConfigureOptions(chat => ApplyProviderDefaults(chat, options.Provider))
            .Build(services);
    }

    /// <summary>The settings a provider gets for a call that does not set its own.</summary>
    internal static void ApplyProviderDefaults(ChatOptions chat, LlmProvider provider)
    {
        if (provider == LlmProvider.Anthropic)
        {
            chat.Reasoning ??= new ReasoningOptions { Effort = ReasoningEffort.Low };
            return;
        }

        // Thinking off: a cloud needs no reasoning, and a small local model spends minutes on it.
        chat.Reasoning ??= new ReasoningOptions { Effort = ReasoningEffort.None };
        chat.Temperature ??= LocalTemperature;
    }

    private static OllamaApiClient CreateOllamaClient(IServiceProvider services, LlmOptions options)
    {
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(OllamaHttpClientName);
        return new OllamaApiClient(http, options.Model);
    }
}
