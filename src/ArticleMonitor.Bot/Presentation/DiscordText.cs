using System.Globalization;
using System.Text;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>
/// Titles and excerpts come from the sources, and keywords and terms from people: untrusted text. Shown as is, it
/// could format the message (markdown), hide a link behind other text, ping someone or, with control and bidi
/// characters, read differently from what it is. Mentions are also blocked by sending every message with no allowed
/// mention.
/// </summary>
internal static class DiscordText
{
    private const string Ellipsis = "…";

    // Discord's markdown: emphasis, code, spoiler, quote, heading, list, masked link and mention brackets.
    private const string MarkdownCharacters = "\\*_~`|<>#-[]()";

    /// <summary>
    /// The text on a single line, without invisible characters, with its markdown escaped, never longer than
    /// <paramref name="maxLength"/> (escapes included): a longer text is cut before a whole character, never inside
    /// an escape, and ends with an ellipsis.
    /// </summary>
    public static string Safe(string text, int maxLength) => Fit(text, maxLength, Escape);

    /// <summary>
    /// As <see cref="Safe"/>, without the escapes: for the fields Discord shows as plain text, such as an embed's
    /// footer, where an escape would show as a backslash.
    /// </summary>
    public static string Plain(string text, int maxLength) => Fit(text, maxLength, rune => rune.ToString());

    private static string Fit(string text, int maxLength, Func<Rune, string> render)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, Ellipsis.Length);

        var pieces = Clean(text).EnumerateRunes().Select(render).ToList();
        if (pieces.Sum(piece => piece.Length) <= maxLength) return string.Concat(pieces);

        var budget = maxLength - Ellipsis.Length;
        var builder = new StringBuilder(maxLength);
        foreach (var piece in pieces)
        {
            if (builder.Length + piece.Length > budget) break;
            builder.Append(piece);
        }

        return builder.Append(Ellipsis).ToString();
    }

    // Line breaks and tabs become spaces; controls, bidi and zero-width characters go.
    private static string Clean(string text) =>
        string.Join(' ', new string([.. text.Where(IsVisible)])
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool IsVisible(char character) =>
        char.IsWhiteSpace(character)
        || CharUnicodeInfo.GetUnicodeCategory(character) is not (UnicodeCategory.Control or UnicodeCategory.Format);

    private static string Escape(Rune rune) =>
        rune.IsAscii && MarkdownCharacters.Contains((char)rune.Value, StringComparison.Ordinal)
            ? $"\\{rune}"
            : rune.ToString();
}
