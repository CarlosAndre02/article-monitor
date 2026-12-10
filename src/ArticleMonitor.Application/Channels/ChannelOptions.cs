using System.ComponentModel.DataAnnotations;

namespace ArticleMonitor.Application.Channels;

public sealed class ChannelOptions
{
    public const string SectionName = "Channels";

    /// <summary>The threshold of a channel linked without one.</summary>
    [Range(typeof(decimal), "0", "1", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal DefaultMinRelevance { get; set; } = 0.70m;
}
