using System.Globalization;
using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;
using Discord;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>
/// The keyword list and a keyword's term cloud. The lengths below keep a full list and a cloud of 30 terms under
/// the 4,096 characters of an embed: a line of the list takes up to about 190, with its channel.
/// </summary>
internal static class KeywordFormatter
{
    public const int KeywordsPerMessage = 20;

    private const int TermMaxLength = 80;
    private const int ModelMaxLength = 100;

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    // The API's names (status, term kind, failure reason) are its contract; unknown ones are shown as they come.
    private static readonly Dictionary<string, string> Statuses = new()
    {
        ["Pending"] = "pendente",
        ["Ready"] = "pronta",
        ["Failed"] = "falhou",
    };

    private static readonly (string Kind, string Label)[] Kinds =
    [
        ("Synonym", "Sinônimos"),
        ("Related", "Relacionados"),
        ("Generic", "Genéricos"),
        ("Negative", "Negativos"),
    ];

    private static readonly Dictionary<string, string> PauseReasons = new()
    {
        ["ChannelNotFound"] = "canal não encontrado",
        ["NoPermission"] = "sem permissão no canal",
    };

    private static readonly Dictionary<string, string> Failures = new()
    {
        ["InvalidResponse"] = "o modelo deu uma resposta inválida",
        ["ProviderUnavailable"] = "o provedor do modelo estava indisponível",
        ["Timeout"] = "o modelo não respondeu a tempo",
        ["Unexpected"] = "erro inesperado",
    };

    public static Reply List(KeywordPageResponse page)
    {
        if (page.Items.Count == 0) return Reply.Of("Nenhuma palavra cadastrada. Use `/palavra add`.");

        var lines = page.Items.Select(keyword =>
            $"`{keyword.Id}` **{Name(keyword.Text)}** · {Status(keyword.Status)}{Channel(keyword.Channel)}");
        var more = page.NextAfter is { } after
            ? new ComponentBuilder()
                .WithButton("Mais", CustomIds.For(CustomIds.KeywordsMore, after), ButtonStyle.Secondary)
                .Build()
            : null;

        return new Reply(
            null,
            [new EmbedBuilder().WithTitle("Palavras-chave").WithDescription(string.Join('\n', lines)).Build()],
            more);
    }

    /// <summary>The keyword with its cloud, or its generation state; one not ready can be generated now.</summary>
    public static Reply Cloud(KeywordDetailsResponse keyword)
    {
        IEnumerable<string> lines =
        [
            .. keyword.Description is { } description
                ? [$"_{DiscordText.Safe(description, KeywordLimits.DescriptionMaxLength)}_"]
                : Array.Empty<string>(),
            Generation(keyword),
            .. Kinds.Select(kind => Terms(kind.Label, keyword.Terms.Where(term => term.Kind == kind.Kind).ToList()))
                .OfType<string>(),
        ];

        var generate = keyword.Status == "Ready"
            ? null
            : new ComponentBuilder()
                .WithButton(
                    "Gerar agora", CustomIds.For(CustomIds.KeywordGenerate, keyword.Id), ButtonStyle.Primary)
                .Build();

        return new Reply(
            null,
            [new EmbedBuilder().WithTitle(Name(keyword.Text)).WithDescription(string.Join('\n', lines)).Build()],
            generate);
    }

    /// <summary>The removal waits for a confirmation: it also deletes the cloud and the relevance.</summary>
    public static Reply ConfirmRemoval(KeywordDetailsResponse keyword) =>
        new(
            Messages.ConfirmRemoval(keyword.Text),
            [],
            new ComponentBuilder()
                .WithButton("Remover", CustomIds.For(CustomIds.KeywordRemove, keyword.Id), ButtonStyle.Danger)
                .WithButton("Cancelar", CustomIds.KeywordRemoveCancel, ButtonStyle.Secondary)
                .Build());

    /// <summary>A keyword as an autocomplete choice: its text, with the status when not searchable yet.</summary>
    public static string Choice(KeywordResponse keyword)
    {
        // Plain text, not markdown, but limited to 100 characters by Discord.
        var name = keyword.Status == "Ready" ? keyword.Text : $"{keyword.Text} ({Status(keyword.Status)})";
        return name.Length <= KeywordLimits.TextMaxLength ? name : name[..(KeywordLimits.TextMaxLength - 1)] + "…";
    }

    // A channel mention shows the channel's current name, and pings nobody.
    private static string Channel(KeywordChannelResponse? channel) => channel switch
    {
        null => string.Empty,
        { PauseReason: { } reason } => $" · <#{channel.ChannelId}> pausado: "
            + (PauseReasons.TryGetValue(reason, out var label) ? label : DiscordText.Safe(reason, 40)),
        _ => $" · <#{channel.ChannelId}> a partir de {Percent.Of(channel.MinRelevance)}",
    };

    private static string Generation(KeywordDetailsResponse keyword) => keyword.Status switch
    {
        "Ready" => $"**{Status(keyword.Status)}** · gerada por "
            + DiscordText.Safe(keyword.CloudModel ?? "?", ModelMaxLength) + GeneratedAt(keyword.CloudGeneratedAt),
        "Failed" => $"**{Status(keyword.Status)}** após {Attempts(keyword.GenerationAttempts)}: "
            + Failure(keyword.FailureReason),
        _ => $"**{Status(keyword.Status)}** · a nuvem está sendo gerada ({Attempts(keyword.GenerationAttempts)})",
    };

    private static string? Terms(string label, IReadOnlyList<KeywordTermResponse> terms) =>
        terms.Count == 0
            ? null
            : $"**{label}:** " + string.Join(", ", terms.Select(term => term.Weight is { } weight
                ? $"{DiscordText.Safe(term.Term, TermMaxLength)} ({weight.ToString("0.00", Brazil)})"
                : DiscordText.Safe(term.Term, TermMaxLength)));

    // Discord shows the timestamp in each reader's time zone.
    private static string GeneratedAt(DateTimeOffset? at) =>
        at is { } instant ? $" em <t:{instant.ToUnixTimeSeconds()}:f>" : string.Empty;

    private static string Attempts(int attempts) => attempts == 1 ? "1 tentativa" : $"{attempts} tentativas";

    private static string Failure(string? reason) =>
        reason is not null && Failures.TryGetValue(reason, out var text) ? text : "motivo desconhecido";

    private static string Status(string status) =>
        Statuses.TryGetValue(status, out var label) ? label : DiscordText.Safe(status, 20);

    private static string Name(string text) => DiscordText.Safe(text, KeywordLimits.TextMaxLength);
}
