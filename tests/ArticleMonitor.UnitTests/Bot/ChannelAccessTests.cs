using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Bot.Delivery;
using Discord;

namespace ArticleMonitor.UnitTests.Bot;

public class ChannelAccessTests
{
    [Fact]
    public void With_every_permission_nothing_is_missing() =>
        Assert.Empty(ChannelAccess.Missing(
            new ChannelPermissions(viewChannel: true, sendMessages: true, embedLinks: true), isThread: false));

    [Fact]
    public void The_missing_permissions_are_named_as_in_discord() =>
        Assert.Equal(
            ["Ver canal", "Enviar mensagens", "Inserir links"],
            ChannelAccess.Missing(ChannelPermissions.None, isThread: false));

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public void A_thread_needs_the_permission_to_send_in_threads(bool inThreads, bool inChannel, bool missing)
    {
        var permissions = new ChannelPermissions(
            viewChannel: true, sendMessages: inChannel, sendMessagesInThreads: inThreads, embedLinks: true);

        var missingNames = ChannelAccess.Missing(permissions, isThread: true);

        Assert.Equal(missing, missingNames.Contains("Enviar mensagens em tópicos"));
    }

    [Theory]
    [InlineData(DiscordErrorCode.UnknownChannel, "ChannelNotFound")]
    [InlineData(DiscordErrorCode.MissingPermissions, "NoPermission")]
    [InlineData(DiscordErrorCode.InsufficientPermissions, "NoPermission")]
    [InlineData(DiscordErrorCode.CannotExecuteOnArchivedThread, "NoPermission")]
    public void A_lasting_refusal_from_discord_pauses_the_channel(DiscordErrorCode code, string outcome) =>
        Assert.Equal(Enum.Parse<PublishOutcome>(outcome), DiscordChannelPublisher.OutcomeOf(code));

    [Theory]
    [InlineData(DiscordErrorCode.UnknownMessage)]
    [InlineData(null)]
    public void Any_other_failure_is_tried_again(DiscordErrorCode? code) =>
        Assert.Null(DiscordChannelPublisher.OutcomeOf(code));
}
