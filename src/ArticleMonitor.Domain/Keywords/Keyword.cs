namespace ArticleMonitor.Domain.Keywords;

/// <summary>A topic of interest. Articles are scored against it once its term cloud exists.</summary>
public sealed class Keyword
{
    private Keyword(KeywordText text, KeywordDescription? description, DateTimeOffset registeredAt)
    {
        Text = text.Value;
        ComparisonKey = text.ComparisonKey;
        Description = description?.Value;
        Status = KeywordStatus.Pending;
        RegisteredAt = registeredAt;
    }

    // Used by EF Core.
    private Keyword()
    {
        Text = null!;
        ComparisonKey = null!;
    }

    public int Id { get; private set; }

    public string Text { get; private set; }

    public string ComparisonKey { get; private set; }

    public string? Description { get; private set; }

    public KeywordStatus Status { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public static Keyword Register(KeywordText text, KeywordDescription? description, DateTimeOffset registeredAt)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new Keyword(text, description, registeredAt);
    }
}
