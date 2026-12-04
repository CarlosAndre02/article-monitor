using System.Globalization;
using System.Text;

namespace ArticleMonitor.Domain;

internal static class Text
{
    public static string CollapseWhitespace(string value) =>
        string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..maxLength];

    public static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return Truncate(CollapseWhitespace(value), maxLength);
    }

    /// <summary>
    /// Text typed by a person, ready to store: no invisible characters, single spaces, composed accents (NFC).
    /// Invisible characters (controls, bidi, zero-width) would make two equal-looking texts differ, or scramble
    /// the text where it is shown.
    /// </summary>
    public static string SanitizeTyped(string value) =>
        CollapseWhitespace(RemoveInvisible(value)).Normalize(NormalizationForm.FormC);

    /// <summary>The text without accents and in lower case, so "Inflação" and "inflacao" compare equal.</summary>
    public static string FoldForComparison(string value)
    {
        var withoutAccents = value.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark);

        return new string([.. withoutAccents]).Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }

    // Whitespace controls (line breaks, tabs) stay, so CollapseWhitespace turns them into spaces.
    private static string RemoveInvisible(string value) =>
        new([.. value.Where(character => char.IsWhiteSpace(character) || !IsInvisible(character))]);

    private static bool IsInvisible(char character) =>
        CharUnicodeInfo.GetUnicodeCategory(character) is UnicodeCategory.Control or UnicodeCategory.Format;
}
