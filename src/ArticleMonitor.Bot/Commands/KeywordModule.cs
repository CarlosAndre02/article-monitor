using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Keywords;
using Discord;
using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// <c>/palavra</c>: registers, lists, shows and removes keywords. Only for who can manage the server, and answered
/// only to who asked. The buttons check the permission again, because Discord applies it to commands only.
/// </summary>
[Group("palavra", "Cadastra, lista, mostra e remove as palavras-chave")]
[DefaultMemberPermissions(GuildPermission.ManageGuild)]
internal sealed class KeywordModule(ArticleMonitorApiClient api) : BotModule
{
    [SlashCommand("add", "Cadastra uma palavra-chave; a nuvem de termos é gerada em seguida")]
    public async Task HandleAddAsync(
        [Summary("texto", "A palavra ou expressão, como em \"Selic\"")]
        [MaxLength(KeywordLimits.TextMaxLength)]
        string text,
        [Summary("descricao", "O que você entende pelo tema; dá contexto à nuvem e à relevância")]
        [MaxLength(KeywordLimits.DescriptionMaxLength)]
        string? description = null)
    {
        await DeferPrivatelyAsync();

        var message = await api.RegisterKeywordAsync(text, description, CancellationToken.None) switch
        {
            ApiResult<KeywordResponse>.Ok created => Messages.Registered(created.Value.Text),
            ApiResult<KeywordResponse>.Conflict => Messages.Duplicate(text),
            ApiResult<KeywordResponse>.Invalid invalid => invalid.Fields.Contains("description")
                ? Messages.InvalidDescription
                : Messages.InvalidText,
            _ => Messages.ApiUnavailable,
        };
        await SendAsync(Reply.Of(message), ephemeral: true);
    }

    [SlashCommand("listar", "Lista as palavras-chave cadastradas")]
    public async Task HandleListAsync()
    {
        await DeferPrivatelyAsync();
        await AnswerPageAsync(await ListAsync(after: null));
    }

    [ComponentInteraction(CustomIds.KeywordsMore + "*", ignoreGroupNames: true)]
    [RequireUserPermission(GuildPermission.ManageGuild)]
    public async Task HandleMoreAsync(string after)
    {
        if (!CustomIds.TryParsePositive(after, out var afterId))
        {
            await RespondAsync(Messages.ButtonExpired, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await DeferAsync();
        var page = await ListAsync(afterId);

        // The previous page loses its button once the next one is shown; on a failure it stays, to try again.
        if (page is ApiResult<KeywordPageResponse>.Ok) await EditAsync(text: null, components: null);
        await AnswerPageAsync(page);
    }

    [SlashCommand("nuvem", "Mostra a nuvem de termos de uma palavra-chave")]
    public async Task HandleCloudAsync(
        [Summary("palavra", "A palavra-chave"), Autocomplete(typeof(KeywordAutocomplete))] int keywordId)
    {
        await DeferPrivatelyAsync();

        switch (await api.FindKeywordAsync(keywordId, CancellationToken.None))
        {
            case ApiResult<KeywordDetailsResponse>.Ok found:
                await SendAsync(KeywordFormatter.Cloud(found.Value), ephemeral: true);
                break;
            case ApiResult<KeywordDetailsResponse>.NotFound:
                await FailAsync(Messages.KeywordNotFound);
                break;
            default:
                await FailAsync(Messages.ApiUnavailable);
                break;
        }
    }

    [ComponentInteraction(CustomIds.KeywordGenerate + "*", ignoreGroupNames: true)]
    [RequireUserPermission(GuildPermission.ManageGuild)]
    public async Task HandleGenerateAsync(string keyword)
    {
        if (!CustomIds.TryParsePositive(keyword, out var keywordId))
        {
            await RespondAsync(Messages.ButtonExpired, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await DeferAsync();
        var message = await api.RequestGenerationAsync(keywordId, CancellationToken.None) switch
        {
            ApiResult<Done>.Ok => Messages.GenerationRequested,
            ApiResult<Done>.NotFound => Messages.KeywordNotFound,
            ApiResult<Done>.Conflict => Messages.CloudAlreadyGenerated,
            _ => null,
        };

        // Unavailable keeps the button, to try again.
        if (message is null) await FailAsync(Messages.ApiUnavailable);
        else await EditAsync(message, components: null);
    }

    [SlashCommand("remover", "Remove uma palavra-chave, com a nuvem e a relevância dos artigos")]
    public async Task HandleRemoveAsync(
        [Summary("palavra", "A palavra-chave"), Autocomplete(typeof(KeywordAutocomplete))] int keywordId)
    {
        await DeferPrivatelyAsync();

        switch (await api.FindKeywordAsync(keywordId, CancellationToken.None))
        {
            case ApiResult<KeywordDetailsResponse>.Ok found:
                await SendAsync(KeywordFormatter.ConfirmRemoval(found.Value), ephemeral: true);
                break;
            case ApiResult<KeywordDetailsResponse>.NotFound:
                await FailAsync(Messages.KeywordNotFound);
                break;
            default:
                await FailAsync(Messages.ApiUnavailable);
                break;
        }
    }

    [ComponentInteraction(CustomIds.KeywordRemove + "*", ignoreGroupNames: true)]
    [RequireUserPermission(GuildPermission.ManageGuild)]
    public async Task HandleConfirmRemovalAsync(string keyword)
    {
        if (!CustomIds.TryParsePositive(keyword, out var keywordId))
        {
            await RespondAsync(Messages.ButtonExpired, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await DeferAsync();
        var message = await api.RemoveKeywordAsync(keywordId, CancellationToken.None) switch
        {
            ApiResult<Done>.Ok => Messages.Removed,
            ApiResult<Done>.NotFound => Messages.KeywordNotFound,
            _ => null,
        };

        // Unavailable keeps the buttons, to try again.
        if (message is null) await FailAsync(Messages.ApiUnavailable);
        else await EditAsync(message, components: null);
    }

    [ComponentInteraction(CustomIds.KeywordRemoveCancel, ignoreGroupNames: true)]
    public async Task HandleCancelRemovalAsync()
    {
        await DeferAsync();
        await EditAsync(Messages.RemovalCancelled, components: null);
    }

    private Task<ApiResult<KeywordPageResponse>> ListAsync(int? after) =>
        api.ListKeywordsAsync(after, KeywordFormatter.KeywordsPerMessage, search: null, CancellationToken.None);

    private Task AnswerPageAsync(ApiResult<KeywordPageResponse> page) =>
        page is ApiResult<KeywordPageResponse>.Ok listed
            ? SendAsync(KeywordFormatter.List(listed.Value), ephemeral: true)
            : FailAsync(Messages.ApiUnavailable);
}
