using ArticleMonitor.Bot.Presentation;
using Discord;
using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// Every answer goes through here, so none carries an allowed mention: a title with "@everyone" pings nobody.
/// Commands defer first, because the API may take longer than the 3 seconds Discord gives to answer.
/// </summary>
internal abstract class BotModule : InteractionModuleBase<SocketInteractionContext>
{
    private bool _deferredPublicly;

    /// <summary>The answer will be seen by the whole channel.</summary>
    protected async Task DeferPubliclyAsync()
    {
        await DeferAsync();
        _deferredPublicly = true;
    }

    /// <summary>The answer will be seen only by who asked.</summary>
    protected Task DeferPrivatelyAsync() => DeferAsync(ephemeral: true);

    protected Task SendAsync(Reply reply, bool ephemeral = false) =>
        FollowupAsync(
            reply.Text,
            embeds: [.. reply.Embeds],
            ephemeral: ephemeral,
            allowedMentions: AllowedMentions.None,
            components: reply.Components);

    /// <summary>
    /// Only to who asked, even after a public defer: the "thinking" message is deleted first, because the first
    /// follow-up would otherwise take its place, in public.
    /// </summary>
    protected async Task FailAsync(string message)
    {
        if (_deferredPublicly)
        {
            await DeleteOriginalResponseAsync();
            _deferredPublicly = false;
        }

        await FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
    }

    /// <summary>Changes the message a button belongs to, e.g. to take the button away once it is used.</summary>
    protected Task EditAsync(string? text, MessageComponent? components) =>
        ModifyOriginalResponseAsync(message =>
        {
            if (text is not null) message.Content = text;
            message.Components = components ?? new ComponentBuilder().Build();
            message.AllowedMentions = AllowedMentions.None;
        });
}
