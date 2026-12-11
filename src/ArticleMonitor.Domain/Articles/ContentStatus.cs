namespace ArticleMonitor.Domain.Articles;

public enum ContentStatus
{
    /// <summary>The article text was extracted from its page.</summary>
    Full,

    /// <summary>Only title and lead from the listing are known: page blocked, unreachable or not extractable.</summary>
    LeadOnly,

    /// <summary>
    /// The retention removed the text and the embedding: the article is no longer scored, only found and delivered.
    /// </summary>
    Expired,
}
