using Discord;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>A message ready to send: its text, embeds and buttons. Never carries an allowed mention.</summary>
internal sealed record Reply(string? Text, IReadOnlyList<Embed> Embeds, MessageComponent? Components)
{
    public static Reply Of(string text) => new(text, [], null);
}
