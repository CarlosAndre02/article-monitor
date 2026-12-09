namespace ArticleMonitor.Application.Articles;

/// <summary>
/// An article's id is given out before it is committed, so with sources stored in parallel a later id may be visible
/// before an earlier one. Whatever walks the articles in id order with a cursor stops at the first one that may still
/// have an earlier one being stored: moving past it would skip the earlier article forever.
/// </summary>
public static class ArticleSettling
{
    /// <summary>Far longer than storing one article takes.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMinutes(1);

    public static bool IsSettled(DateTimeOffset collectedAt, DateTimeOffset now) => collectedAt <= now - Delay;
}
