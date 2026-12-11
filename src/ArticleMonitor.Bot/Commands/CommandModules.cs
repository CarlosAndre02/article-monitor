using Discord.Interactions;

namespace ArticleMonitor.Bot.Commands;

internal static class CommandModules
{
    /// <summary>
    /// Adds the bot's modules. Listed one by one: loading by assembly only finds public modules, and these are
    /// internal, like the rest of the bot.
    /// </summary>
    public static async Task AddBotModulesAsync(this InteractionService interactions, IServiceProvider services)
    {
        await interactions.AddModuleAsync<KeywordModule>(services);
        await interactions.AddModuleAsync<SearchModule>(services);
        await interactions.AddModuleAsync<StatusModule>(services);
    }
}
