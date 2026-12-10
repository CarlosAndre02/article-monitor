using System.ComponentModel.DataAnnotations;

namespace ArticleMonitor.Application.Search;

public sealed class SearchOptions
{
    public const string SectionName = "Search";

    /// <summary>The threshold of a search that asks for none.</summary>
    [Range(typeof(decimal), "0", "1", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)]
    public decimal DefaultMinRelevance { get; set; } = 0.60m;
}
