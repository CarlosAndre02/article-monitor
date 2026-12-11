using System.Globalization;
using ArticleMonitor.Contracts.Operations;
using Discord;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>
/// <c>/status</c>: one line per source with its latest run, then the keywords and the embedding backlog. Discord
/// shows each time relative to now, in the reader's time zone.
/// </summary>
internal static class StatusFormatter
{
    /// <summary>A line takes up to about 150 characters, so this many fit in the 4,096 of an embed.</summary>
    public const int MaxSources = 25;

    private const int SourceMaxLength = 50;

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    // The API's names are its contract; unknown ones are shown as they come.
    private static readonly Dictionary<string, (string Icon, string Label)> Runs = new()
    {
        ["Running"] = ("🔄", "coletando"),
        ["Succeeded"] = ("✅", "concluída"),
        ["PartiallySucceeded"] = ("⚠️", "com falhas"),
        ["Failed"] = ("❌", "falhou"),
        ["Interrupted"] = ("⏸️", "interrompida"),
    };

    public static Reply Status(StatusResponse status)
    {
        var lines = status.Sources.Take(MaxSources).Select(Source).ToList();
        if (status.Sources.Count == 0) lines.Add("Nenhuma fonte registrada: o worker ainda não rodou.");
        if (status.Sources.Count > MaxSources) lines.Add($"… e mais {status.Sources.Count - MaxSources} fontes");

        var embed = new EmbedBuilder()
            .WithTitle("Status do article-monitor")
            .WithDescription(string.Join('\n', lines))
            .AddField("Palavras", Keywords(status.Keywords))
            .AddField("Artigos esperando embedding", status.ArticlesAwaitingEmbedding.ToString("N0", Brazil))
            .Build();

        return new Reply(null, [embed], null);
    }

    private static string Source(SourceStatusResponse source)
    {
        var name = $"**{DiscordText.Safe(source.Source, SourceMaxLength)}**";
        var disabled = source.IsEnabled ? string.Empty : " · desabilitada";
        if (source.LastRun is not { } run) return $"⚪ {name} · nunca coletada{disabled}";

        var (icon, label) = Runs.TryGetValue(run.Status, out var known)
            ? known
            : ("❔", DiscordText.Safe(run.Status, 20));
        string[] flags =
        [
            .. run.PossibleGap ? ["possível lacuna"] : Array.Empty<string>(),
            .. run.DegradedContent ? ["conteúdo degradado"] : Array.Empty<string>(),
        ];
        if (flags.Length > 0 && run.Status == "Succeeded") icon = "⚠️";

        return $"{icon} {name} · <t:{run.StartedAt.ToUnixTimeSeconds()}:R> · {label} · {Added(run.Added)}"
            + string.Concat(flags.Select(flag => $" · {flag}"))
            + disabled;
    }

    private static string Added(int added) => added == 1 ? "1 novo" : $"{added} novos";

    private static string Keywords(KeywordCountsResponse keywords) =>
        $"{keywords.Ready} prontas · {keywords.Pending} pendentes · {keywords.Failed} com falha";
}
