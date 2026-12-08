namespace ArticleMonitor.Domain.Keywords;

/// <summary>What the keyword's owner means by it, in their own words. Optional.</summary>
public sealed record KeywordDescription
{
    public const int MaxLength = 500;

    private KeywordDescription(string value) => Value = value;

    public string Value { get; }

    /// <summary>
    /// A blank description means no description: true, with <paramref name="description"/> null.
    /// False only when the sanitized text is too long.
    /// </summary>
    public static bool TryCreate(string? raw, out KeywordDescription? description)
    {
        description = null;
        var value = raw is null ? string.Empty : Text.SanitizeTyped(raw);
        if (value.Length > MaxLength) return false;

        if (value.Length > 0) description = new KeywordDescription(value);
        return true;
    }

    /// <summary>A description already accepted once, such as a stored one. Throws when it is not valid.</summary>
    public static KeywordDescription? From(string? value) =>
        TryCreate(value, out var description)
            ? description
            : throw new ArgumentException("Description over the limit.", nameof(value));

    public override string ToString() => Value;
}
