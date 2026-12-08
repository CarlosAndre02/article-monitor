namespace ArticleMonitor.Worker.Commands;

/// <summary>
/// Article text comes from the sources. Printed as is, an escape sequence in it would be run by the terminal
/// (colors, cursor moves, hidden or rewritten lines), and bidi controls could make it read differently.
/// </summary>
internal static class TerminalText
{
    public static string Safe(string text) => new([.. text.Where(IsSafe)]);

    private static bool IsSafe(char character) =>
        character is '\n' or '\t' || !(char.IsControl(character) || IsBidiControl(character));

    private static bool IsBidiControl(char character) =>
        character is '؜' or '‎' or '‏' or (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩');
}
