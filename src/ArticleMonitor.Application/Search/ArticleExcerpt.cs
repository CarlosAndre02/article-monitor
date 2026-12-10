namespace ArticleMonitor.Application.Search;

/// <summary>
/// The short excerpt shown with a result: the article text is copyrighted, so a result carries the link, the title
/// and the start of the lead only.
/// </summary>
public static class ArticleExcerpt
{
    public const int MaxLength = 200;

    private const string Ellipsis = "…";

    // Left dangling before the ellipsis, they would read as part of a cut sentence.
    private static readonly char[] TrailingSeparators = [' ', ',', ';', ':'];

    /// <summary>
    /// The lead up to <see cref="MaxLength"/> characters, cut at the last space and ended with an ellipsis when
    /// longer. Null when there is no lead.
    /// </summary>
    public static string? From(string? lead)
    {
        if (string.IsNullOrWhiteSpace(lead)) return null;

        var text = lead.Trim();
        if (text.Length <= MaxLength) return text;

        var cut = text[..MaxLength];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > 0) cut = cut[..lastSpace];
        else if (char.IsHighSurrogate(cut[^1])) cut = cut[..^1];

        return cut.TrimEnd(TrailingSeparators) + Ellipsis;
    }
}
