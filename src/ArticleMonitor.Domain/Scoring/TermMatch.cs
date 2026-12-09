namespace ArticleMonitor.Domain.Scoring;

/// <summary>How many times a term appeared in each field of an article: the explanation of a score.</summary>
public sealed record TermMatch(string Term, int Title, int Lead, int Body)
{
    public int Total => Title + Lead + Body;

    /// <summary>In the title or the lead, where a match says the most about the article.</summary>
    public bool InHeadline => Title > 0 || Lead > 0;

    public TextField BestField => Title > 0 ? TextField.Title : Lead > 0 ? TextField.Lead : TextField.Body;
}
