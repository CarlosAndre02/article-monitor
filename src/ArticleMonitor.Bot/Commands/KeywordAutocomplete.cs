using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Keywords;
using Discord;
using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

/// <summary>
/// Suggests the keywords starting with what was typed, ignoring case and accents. The choice carries the keyword's
/// id, so the commands never look a keyword up by its text.
/// </summary>
internal sealed class KeywordAutocomplete(ArticleMonitorApiClient api) : AutocompleteHandler
{
    // Discord shows at most 25 choices.
    private const int MaxChoices = 25;

    // An autocomplete cannot be deferred: past 3 seconds, Discord drops the answer.
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(2);

    public override async Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context,
        IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter,
        IServiceProvider services)
    {
        using var deadline = new CancellationTokenSource(Deadline);
        var typed = autocompleteInteraction.Data.Current.Value?.ToString();

        // Unavailable: no choices, rather than an error the person cannot act on.
        var page = await api.ListKeywordsAsync(after: null, MaxChoices, typed, deadline.Token);
        return AutocompletionResult.FromSuccess(page is ApiResult<KeywordPageResponse>.Ok listed
            ? listed.Value.Items.Select(keyword => new AutocompleteResult(KeywordFormatter.Choice(keyword), keyword.Id))
            : []);
    }
}
