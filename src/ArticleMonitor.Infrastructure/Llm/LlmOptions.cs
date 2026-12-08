using System.ComponentModel.DataAnnotations;

namespace ArticleMonitor.Infrastructure.Llm;

public enum LlmProvider
{
    /// <summary>A local model served by Ollama.</summary>
    Ollama,

    /// <summary>Claude, through the Anthropic API. Needs <see cref="LlmOptions.AnthropicApiKey"/>.</summary>
    Anthropic,
}

/// <summary>Which LLM generates the term clouds. Switching provider or model is configuration (ADR 0009).</summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";
    public const int ModelMaxLength = 80;

    /// <summary>Configuration key of the Anthropic API key: user-secrets or an environment variable.</summary>
    public const string AnthropicApiKeyName = "ANTHROPIC_API_KEY";

    public LlmProvider Provider { get; set; } = LlmProvider.Ollama;

    /// <summary>The provider's model id, e.g. <c>claude-haiku-5-5</c> or <c>gemma3:4b</c>.</summary>
    [Required]
    [StringLength(ModelMaxLength)]
    public string Model { get; set; } = string.Empty;

    /// <summary>Address of the Ollama server; plain HTTP is expected on the local machine.</summary>
    [Required]
    public Uri OllamaEndpoint { get; set; } = new("http://localhost:11434");

    /// <summary>Longest wait for one cloud. A small model on the CPU takes 30 to 90 seconds.</summary>
    [Range(typeof(TimeSpan), "00:00:10", "00:30:00")]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Read only from <see cref="AnthropicApiKeyName"/> at the root of the configuration, never from this section,
    /// so the key cannot sit in appsettings.json (ADR 0002).
    /// </summary>
    public string? AnthropicApiKey { get; set; }

    /// <summary>How the generated cloud records its origin, e.g. <c>anthropic/claude-haiku-5-5</c>.</summary>
    public string ModelLabel => $"{Provider.ToString().ToLowerInvariant()}/{Model}";
}
