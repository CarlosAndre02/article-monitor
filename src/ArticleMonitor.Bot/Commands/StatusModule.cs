using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Operations;
using Discord;
using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// <c>/status</c>: how the collection and the pipeline after it are doing. Operation, like <c>/palavra</c>: only for
/// who can manage the server, and seen only by who asked.
/// </summary>
[DefaultMemberPermissions(GuildPermission.ManageGuild)]
internal sealed class StatusModule(ArticleMonitorApiClient api) : BotModule
{
    [SlashCommand("status", "Mostra a última coleta de cada fonte, as palavras por estado e o embedding pendente")]
    public async Task HandleStatusAsync()
    {
        await DeferPrivatelyAsync();

        if (await api.GetStatusAsync(CancellationToken.None) is ApiResult<StatusResponse>.Ok status)
            await SendAsync(StatusFormatter.Status(status.Value), ephemeral: true);
        else
            await FailAsync(Messages.ApiUnavailable);
    }
}
