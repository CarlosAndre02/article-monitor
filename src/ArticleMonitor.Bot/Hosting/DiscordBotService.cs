using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Bot.Presentation;
using Discord;
using Discord.Interactions;
using Discord.Net;
using Discord.WebSocket;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Bot.Hosting;

/// <summary>
/// Connects to the Discord gateway, an outgoing connection, so the bot needs no public address. Registers the
/// commands in the configured server, where they show up at once (global commands take up to an hour), and hands
/// every interaction to the command modules.
/// </summary>
internal sealed partial class DiscordBotService(
    DiscordSocketClient client,
    InteractionService interactions,
    IServiceProvider services,
    IOptions<DiscordOptions> options,
    ILogger<DiscordBotService> logger) : BackgroundService
{
    // Ready fires again on every reconnection; the commands are registered once.
    private int _commandsRegistered;

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await client.StopAsync();
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        client.Log += HandleLogAsync;
        interactions.Log += HandleLogAsync;
        client.Ready += HandleReadyAsync;
        client.InteractionCreated += HandleInteractionAsync;
        interactions.InteractionExecuted += HandleExecutedAsync;

        await interactions.AddBotModulesAsync(services);
        await client.LoginAsync(TokenType.Bot, options.Value.Token);
        await client.StartAsync();
    }

    private async Task HandleReadyAsync()
    {
        if (Interlocked.Exchange(ref _commandsRegistered, 1) == 1) return;

        try
        {
            var commands = await interactions.RegisterCommandsToGuildAsync(options.Value.GuildId);
            LogCommandsRegistered(logger, commands.Count, options.Value.GuildId);
        }
        catch (HttpException exception)
        {
            Volatile.Write(ref _commandsRegistered, 0);
            LogRegistrationFailed(logger, exception, options.Value.GuildId);
        }
    }

    // The modules run apart (RunMode.Async), so a slow API never holds the gateway.
    private Task HandleInteractionAsync(SocketInteraction interaction) =>
        interactions.ExecuteCommandAsync(new SocketInteractionContext(client, interaction), services);

    private async Task HandleExecutedAsync(ICommandInfo? command, IInteractionContext context, IResult result)
    {
        if (result.IsSuccess || context.Interaction is IAutocompleteInteraction) return;

        LogInteractionFailed(logger, command?.Name, result.Error, result.ErrorReason);
        var message = result.Error == InteractionCommandError.UnmetPrecondition
            ? Messages.NotAllowed
            : Messages.Unexpected;

        if (context.Interaction.HasResponded)
            await context.Interaction.FollowupAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
        else
            await context.Interaction.RespondAsync(message, ephemeral: true, allowedMentions: AllowedMentions.None);
    }

    private Task HandleLogAsync(LogMessage message)
    {
        LogDiscord(logger, Level(message.Severity), message.Exception, message.Source, message.Message);
        return Task.CompletedTask;
    }

    private static LogLevel Level(LogSeverity severity) => severity switch
    {
        LogSeverity.Critical => LogLevel.Critical,
        LogSeverity.Error => LogLevel.Error,
        LogSeverity.Warning => LogLevel.Warning,
        LogSeverity.Info => LogLevel.Information,
        LogSeverity.Verbose => LogLevel.Debug,
        _ => LogLevel.Trace,
    };

    [LoggerMessage(Message = "Discord {DiscordSource}: {DiscordMessage}")]
    private static partial void LogDiscord(
        ILogger logger, LogLevel level, Exception? exception, string discordSource, string? discordMessage);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} commands registered in server {GuildId}")]
    private static partial void LogCommandsRegistered(ILogger logger, int count, ulong guildId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Commands not registered in server {GuildId}: is the bot in it, invited with applications.commands?")]
    private static partial void LogRegistrationFailed(ILogger logger, Exception exception, ulong guildId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Interaction {Command} failed: {Error} {Reason}")]
    private static partial void LogInteractionFailed(
        ILogger logger, string? command, InteractionCommandError? error, string? reason);
}
