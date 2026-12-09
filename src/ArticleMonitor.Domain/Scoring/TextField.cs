namespace ArticleMonitor.Domain.Scoring;

/// <summary>Where in an article a term appeared, from the strongest evidence to the weakest.</summary>
public enum TextField
{
    Title,
    Lead,
    Body,
}
