using System.Globalization;
using System.Text;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Infrastructure.Alerts;

/// <summary>
/// The text of each alert, in Portuguese, for the people in the channel. It carries counters, the source key, from
/// the code, and the keyword, escaped because people type it. Each message stays well below Discord's 2,000
/// characters.
/// </summary>
internal static class OpsAlertMessage
{
    // Discord's markdown: emphasis, code, spoiler, quote, heading, list, masked link and mention brackets.
    private const string MarkdownCharacters = "\\*_~`|<>#-[]()";

    public static string For(OpsAlert alert) => alert switch
    {
        CollectionRunAlert run => Run(run),
        KeywordFailedAlert keyword =>
            $"⚠️ A nuvem da palavra {keyword.KeywordId} ({Escape(keyword.Keyword)}) falhou depois de "
            + $"{keyword.Attempts} tentativas: {Failure(keyword.Reason)}. Gere de novo com `/palavra nuvem`.",
        EmbeddingStalledAlert stalled =>
            $"⚠️ O embedding falhou {stalled.Failures} vezes seguidas: artigos e palavras novos não estão sendo "
            + "pontuados. O Ollama está no ar?",
        EmbeddingRecoveredAlert recovered =>
            $"✅ O embedding voltou a funcionar, depois de {recovered.Failures} falhas seguidas.",
        RetentionFailedAlert retention =>
            $"⚠️ A retenção falhou {retention.Failures} vezes seguidas: o banco continua crescendo. "
            + "Veja os logs do worker.",
        _ => throw new ArgumentOutOfRangeException(nameof(alert), alert.GetType().Name, "Unknown alert."),
    };

    private static string Run(CollectionRunAlert run)
    {
        string[] reasons =
        [
            .. run.PossibleGap ? ["possível lacuna"] : Array.Empty<string>(),
            .. run.DegradedContent ? ["conteúdo degradado"] : Array.Empty<string>(),
        ];
        var outcome = run.Status == RunStatus.Failed ? "falhou" : "terminou";
        var headline = reasons.Length == 0 ? outcome : $"{outcome} com {string.Join(" e ", reasons)}";

        return $"⚠️ Coleta de {run.Source} {headline} · execução {run.RunId}\n"
            + Counters(run)
            + $"\nLogs no Seq: `RunId = {run.RunId}`";
    }

    private static string Counters(CollectionRunAlert run)
    {
        (string Label, int Count, bool Always)[] counters =
        [
            ("descobertos", run.Discovered, true),
            ("novos", run.Added, true),
            ("falhas", run.Failures, true),
            ("bloqueados pelo robots.txt", run.BlockedByRobots, false),
            ("só lead", run.LeadOnly, false),
            ("extrator genérico", run.ExtractionFallbacks, false),
        ];

        return string.Join(
            " · ",
            counters
                .Where(counter => counter.Always || counter.Count > 0)
                .Select(counter => string.Create(CultureInfo.InvariantCulture, $"{counter.Label} {counter.Count}")));
    }

    private static string Failure(GenerationFailure? reason) => reason switch
    {
        GenerationFailure.InvalidResponse => "o modelo deu uma resposta inválida",
        GenerationFailure.ProviderUnavailable => "o provedor do modelo estava indisponível",
        GenerationFailure.Timeout => "o modelo não respondeu a tempo",
        _ => "erro inesperado",
    };

    // The same rule as the bot's DiscordText, which this layer cannot reference: one line, no invisible characters,
    // markdown escaped.
    private static string Escape(string text)
    {
        var visible = new string([.. text.Where(IsVisible)]);
        var oneLine = string.Join(' ', visible.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.Concat(oneLine.EnumerateRunes().Select(EscapeRune));
    }

    private static bool IsVisible(char character) =>
        char.IsWhiteSpace(character)
        || CharUnicodeInfo.GetUnicodeCategory(character) is not (UnicodeCategory.Control or UnicodeCategory.Format);

    private static string EscapeRune(Rune rune) =>
        rune.IsAscii && MarkdownCharacters.Contains((char)rune.Value, StringComparison.Ordinal)
            ? $"\\{rune}"
            : rune.ToString();
}
