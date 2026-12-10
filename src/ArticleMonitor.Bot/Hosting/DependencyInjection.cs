using System.ComponentModel.DataAnnotations;
using ArticleMonitor.Bot.Delivery;
using Discord;
using Discord.Interactions;
using Discord.WebSocket;

namespace ArticleMonitor.Bot.Hosting;

internal sealed class DiscordOptions
{
    public const string SectionName = "Discord";

    /// <summary>
    /// The bot's token, from the Developer Portal. Development and production use different applications: two
    /// processes with the same token receive the same interactions and both answer.
    /// </summary>
    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>The server where the commands are registered.</summary>
    [Range(1UL, ulong.MaxValue, ErrorMessage = "Discord:GuildId must be the id of the server the bot is in.")]
    public ulong GuildId { get; set; }
}

internal static class DependencyInjection
{
    public static IServiceCollection AddDiscordBot(this IServiceCollection services)
    {
        services.AddOptions<DiscordOptions>()
            .BindConfiguration(DiscordOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Slash commands, buttons and autocomplete reach the bot as interactions: no privileged intent, not even
        // Message Content, is needed.
        services.AddSingleton(new DiscordSocketClient(new DiscordSocketConfig
        {
            GatewayIntents = GatewayIntents.Guilds,
            LogLevel = LogSeverity.Info,
        }));
        services.AddSingleton(provider => new InteractionService(
            provider.GetRequiredService<DiscordSocketClient>(),
            new InteractionServiceConfig { DefaultRunMode = RunMode.Async, LogLevel = LogSeverity.Info }));
        services.AddHostedService<DiscordBotService>();

        services.AddSingleton<IChannelPublisher, DiscordChannelPublisher>();
        services.AddTransient<ChannelDeliveryRun>();
        services.AddHostedService<ChannelDeliveryService>();

        return services;
    }
}
