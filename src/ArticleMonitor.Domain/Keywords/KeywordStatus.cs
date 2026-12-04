namespace ArticleMonitor.Domain.Keywords;

public enum KeywordStatus
{
    /// <summary>Registered; its term cloud is not generated yet, so it matches no article.</summary>
    Pending,
}
