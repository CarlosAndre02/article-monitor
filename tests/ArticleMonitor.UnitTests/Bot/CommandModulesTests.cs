using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Commands;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.UnitTests.Bot;

/// <summary>The modules as Discord.Net reads them, without connecting to Discord.</summary>
public class CommandModulesTests
{
    [Fact]
    public async Task The_commands_are_palavra_buscar_and_status()
    {
        using var interactions = await LoadAsync();

        Assert.Equal(
            [
                "buscar", "palavra add", "palavra canal", "palavra canal-remover", "palavra listar", "palavra nuvem",
                "palavra remover", "status",
            ],
            interactions.SlashCommands
                .Select(command => command.Module.IsSlashGroup
                    ? $"{command.Module.SlashGroupName} {command.Name}"
                    : command.Name)
                .Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Only_who_manages_the_server_sees_palavra_and_status()
    {
        using var interactions = await LoadAsync();

        var keywords = interactions.Modules.Single(module => module.SlashGroupName == "palavra");
        var status = interactions.SlashCommands.Single(command => command.Name == "status");
        var search = interactions.SlashCommands.Single(command => command.Name == "buscar");

        Assert.Equal(GuildPermission.ManageGuild, keywords.DefaultMemberPermissions);
        Assert.Equal(GuildPermission.ManageGuild, status.Module.DefaultMemberPermissions);
        Assert.Null(search.DefaultMemberPermissions ?? search.Module.DefaultMemberPermissions);
    }

    [Fact]
    public async Task Every_button_has_a_handler()
    {
        using var interactions = await LoadAsync();

        Assert.Equal(
            [
                CustomIds.KeywordGenerate + "*", CustomIds.KeywordRemoveCancel, CustomIds.KeywordRemove + "*",
                CustomIds.KeywordsMore + "*", SearchPageId.Prefix + "*",
            ],
            interactions.ComponentCommands.Select(command => command.Name).Order(StringComparer.Ordinal));
    }

    private static async Task<InteractionService> LoadAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ArticleMonitorApi:BaseUrl"] = "http://localhost:5080",
                ["ArticleMonitorApi:Key"] = "bot-tests-key-0123456789abcdefghij",
            })
            .Build();
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddArticleMonitorApi()
            .BuildServiceProvider();

        var interactions = new InteractionService(new DiscordSocketClient());
        await interactions.AddBotModulesAsync(services);
        return interactions;
    }
}
