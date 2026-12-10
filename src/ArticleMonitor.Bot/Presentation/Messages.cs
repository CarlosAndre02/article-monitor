using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>What the bot answers when a command cannot do what was asked.</summary>
internal static class Messages
{
    public const string ApiUnavailable = "O article-monitor não respondeu. Tente de novo em instantes.";

    public const string KeywordNotFound = "Essa palavra não existe; ela pode ter sido removida.";

    public const string KeywordNotReady =
        "Essa palavra ainda não tem nuvem de termos, então nenhum artigo foi avaliado. Veja o estado com "
        + "`/palavra nuvem`.";

    public const string CloudAlreadyGenerated = "A nuvem dessa palavra já foi gerada.";

    public const string ButtonExpired = "Esse botão não vale mais. Rode o comando de novo.";

    public const string NotAllowed = "Você não tem permissão para isso.";

    public const string Unexpected = "Algo deu errado. Tente de novo em instantes.";

    public const string RemovalCancelled = "Remoção cancelada.";

    public const string Removed = "Palavra removida, com a nuvem e a relevância.";

    public const string Unlinked = "Essa palavra não envia mais artigos a um canal.";

    public const string NotLinked = "Essa palavra não está ligada a um canal.";

    public const string ChannelChanged = "O canal dessa palavra mudou enquanto isso. Rode o comando de novo.";

    public const string GenerationRequested =
        "Geração pedida. A nuvem fica pronta em instantes; veja com `/palavra nuvem`.";

    public static readonly string InvalidText =
        $"A palavra precisa ter de 1 a {KeywordLimits.TextMaxLength} caracteres, com pelo menos uma letra ou dígito.";

    public static readonly string InvalidDescription =
        $"A descrição pode ter até {KeywordLimits.DescriptionMaxLength} caracteres.";

    public static string Duplicate(string text) =>
        $"**{DiscordText.Safe(text, KeywordLimits.TextMaxLength)}** já está cadastrada, sem diferença de acento ou "
        + "caixa.";

    public static string Registered(string text) =>
        $"**{DiscordText.Safe(text, KeywordLimits.TextMaxLength)}** cadastrada. A nuvem de termos é gerada em "
        + "instantes; veja com `/palavra nuvem`.";

    public static string Linked(ulong channelId, decimal minRelevance) =>
        $"Os artigos dessa palavra a partir de {Percent.Of(minRelevance)} vão para <#{channelId}>. Primeiro chega um "
        + $"resumo com os {ChannelLimits.DigestSize} mais relevantes já coletados; depois, cada artigo novo.";

    /// <param name="permissions">Their names in Discord's settings.</param>
    public static string MissingPermissions(ulong channelId, IEnumerable<string> permissions) =>
        $"Não consigo enviar artigos em <#{channelId}>. Me dê, nesse canal: {string.Join(", ", permissions)}.";

    public static string ConfirmRemoval(string text) =>
        $"Remover **{DiscordText.Safe(text, KeywordLimits.TextMaxLength)}**? A nuvem e a relevância dos artigos "
        + "também são apagadas.";
}
