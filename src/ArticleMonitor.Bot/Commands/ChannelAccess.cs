using Discord;
using Discord.Rest;
using Discord.WebSocket;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// What the bot needs in a channel to send articles there: seeing it, writing in it and embedding links.
/// </summary>
internal static class ChannelAccess
{
    /// <summary>
    /// The permissions the bot lacks, by their names in Discord's settings; empty when it has them all.
    /// </summary>
    /// <param name="permissions">The bot's in the channel, or in a thread's parent channel.</param>
    public static IReadOnlyList<string> Missing(ChannelPermissions permissions, bool isThread)
    {
        (bool Has, string Name)[] needed =
        [
            (permissions.ViewChannel, "Ver canal"),
            isThread
                ? (permissions.SendMessagesInThreads, "Enviar mensagens em tópicos")
                : (permissions.SendMessages, "Enviar mensagens"),
            (permissions.EmbedLinks, "Inserir links"),
        ];

        return [.. needed.Where(permission => !permission.Has).Select(permission => permission.Name)];
    }

    /// <summary>
    /// Where the bot's permissions for <paramref name="channel"/> come from: a thread has none of its own, so they
    /// are its parent's. Null when the parent is not known.
    /// </summary>
    public static IGuildChannel? PermissionSource(IGuildChannel channel, SocketGuild guild) => channel switch
    {
        SocketThreadChannel thread => thread.ParentChannel,
        RestThreadChannel thread => guild.GetChannel(thread.ParentChannelId),
        _ => channel,
    };
}
