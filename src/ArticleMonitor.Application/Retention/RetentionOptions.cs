using System.ComponentModel.DataAnnotations;
using ArticleMonitor.Domain.Articles;

namespace ArticleMonitor.Application.Retention;

public sealed class RetentionOptions
{
    public const string SectionName = "Retention";

    /// <summary>
    /// Every article keeps its text and embedding this long, so a new keyword is matched against them. Nothing
    /// published before it is collected.
    /// </summary>
    [Range(typeof(TimeSpan), "1.00:00:00", "365.00:00:00")]
    public TimeSpan Window { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    /// A relevant article keeps its text and embedding this much longer, so a rescoring still reaches it.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "365.00:00:00")]
    public TimeSpan RelevantGrace { get; set; } = TimeSpan.FromDays(7);

    /// <summary>An expired article is still found and delivered this much longer, then removed.</summary>
    [Range(typeof(TimeSpan), "00:00:00", "365.00:00:00")]
    public TimeSpan MetadataGrace { get; set; } = TimeSpan.FromDays(7);

    /// <summary>The relevance, for some keyword, from which an article counts as relevant.</summary>
    [Range(typeof(decimal), "0", "1", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal MinRelevance { get; set; } = 0.60m;

    public RetentionPolicy Policy() => new(Window, RelevantGrace, MetadataGrace, MinRelevance);
}
