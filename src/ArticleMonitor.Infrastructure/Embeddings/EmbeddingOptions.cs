using System.ComponentModel.DataAnnotations;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Infrastructure.Embeddings;

/// <summary>
/// The local model that embeds keywords and articles (ADR 0011). The prompts follow EmbeddingGemma's format
/// (<see cref="EmbeddingPrompt"/>): another model needs its own, and new similarity marks in <c>Relevance</c>.
/// </summary>
public sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public const int ModelMaxLength = 80;

    /// <summary>The Ollama model, e.g. <c>embeddinggemma</c>.</summary>
    [Required]
    [StringLength(ModelMaxLength)]
    public string Model { get; set; } = "embeddinggemma";

    /// <summary>Address of the Ollama server; plain HTTP is expected on the local machine.</summary>
    [Required]
    public Uri OllamaEndpoint { get; set; } = new("http://localhost:11434");

    /// <summary>
    /// Longest wait for one batch. A batch on the CPU takes a few seconds; loading the model, a few more.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:05", "00:10:00")]
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How each embedding records its origin, e.g. <c>ollama/embeddinggemma@256</c>.</summary>
    public string ModelLabel => $"ollama/{Model}@{Embedding.Dimensions}";
}
