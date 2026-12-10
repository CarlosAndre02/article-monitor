using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Search;
using Discord;
using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// <c>/buscar</c>: the articles of a keyword above a relevance, newest first. The results are public, so the channel
/// keeps the history of its topic; failures are shown only to who asked.
/// </summary>
internal sealed class SearchModule(ArticleMonitorApiClient api) : BotModule
{
    [SlashCommand("buscar", "Lista os artigos de uma palavra-chave a partir de uma relevância, mais recentes primeiro")]
    public async Task HandleSearchAsync(
        [Summary("palavra", "A palavra-chave"), Autocomplete(typeof(KeywordAutocomplete))] int keywordId,
        [Summary("min", "Relevância mínima, de 0 a 100; sem ela, vale o padrão")] [MinValue(0)] [MaxValue(100)]
        int? minPercent = null)
    {
        await DeferPubliclyAsync();
        await AnswerAsync(keywordId, await SearchAsync(keywordId, minPercent, after: null));
    }

    [ComponentInteraction(SearchPageId.Prefix + "*")]
    public async Task HandleMoreAsync(string page)
    {
        if (!SearchPageId.TryParse(page, out var id))
        {
            await RespondAsync(Messages.ButtonExpired, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await DeferAsync();
        var result = await SearchAsync(id.KeywordId, id.MinPercent, id.After);

        // The previous page loses its button once the next one is shown; on a failure it stays, to try again.
        if (result is ApiResult<RelevantArticlePageResponse>.Ok) await EditAsync(text: null, components: null);
        await AnswerAsync(id.KeywordId, result);
    }

    private Task<ApiResult<RelevantArticlePageResponse>> SearchAsync(int keywordId, int? minPercent, long? after)
    {
        var minRelevance = minPercent is { } percent ? Percent.ToShare(percent) : (decimal?)null;
        return api.SearchAsync(
            keywordId, minRelevance, after, SearchResultFormatter.ResultsPerMessage, CancellationToken.None);
    }

    private Task AnswerAsync(int keywordId, ApiResult<RelevantArticlePageResponse> result) => result switch
    {
        ApiResult<RelevantArticlePageResponse>.Ok found =>
            SendAsync(SearchResultFormatter.Page(keywordId, found.Value)),
        ApiResult<RelevantArticlePageResponse>.NotFound => FailAsync(Messages.KeywordNotFound),
        ApiResult<RelevantArticlePageResponse>.Conflict => FailAsync(Messages.KeywordNotReady),
        _ => FailAsync(Messages.ApiUnavailable),
    };
}
