using System.Net.Http.Json;
using System.Text.Json.Serialization;
using ArticleMonitor.Application.Operations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Infrastructure.Alerts;

/// <summary>
/// Posts each alert to a Discord webhook. One attempt: an alert that does not go out is logged, and the work that
/// raised it goes on. The webhook URL holds its token, so it is never logged, by this class or by the HTTP client.
/// </summary>
internal sealed partial class DiscordWebhookAlerts(
    IHttpClientFactory httpClients,
    IOptions<AlertsOptions> options,
    ILogger<DiscordWebhookAlerts> logger) : IOpsAlerts
{
    public const string HttpClientName = "discord-webhook";

    // No mention is allowed, whatever the text holds.
    private static readonly AllowedMentions NoMentions = new([]);

    public async Task SendAsync(OpsAlert alert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alert);

        var message = new WebhookMessage(OpsAlertMessage.For(alert), NoMentions);
        try
        {
            using var http = httpClients.CreateClient(HttpClientName);
            using var response = await http.PostAsJsonAsync(
                options.Value.DiscordWebhookUrl, message, cancellationToken);

            if (response.IsSuccessStatusCode) LogSent(logger, alert.GetType().Name);
            else LogRefused(logger, alert.GetType().Name, (int)response.StatusCode);
        }
        // Only the exception's type: its message or inner exceptions could carry the address.
        catch (Exception exception)
        {
            LogFailed(logger, alert.GetType().Name, exception.GetType().Name);
        }
    }

    private sealed record WebhookMessage(
        [property: JsonPropertyName("content")] string Content,
        [property: JsonPropertyName("allowed_mentions")] AllowedMentions AllowedMentions);

    private sealed record AllowedMentions([property: JsonPropertyName("parse")] string[] Parse);

    [LoggerMessage(Level = LogLevel.Information, Message = "Alert {Alert} sent to Discord")]
    private static partial void LogSent(ILogger logger, string alert);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Alert {Alert} refused by Discord with status {Status}: is the webhook still there?")]
    private static partial void LogRefused(ILogger logger, string alert, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alert {Alert} not sent to Discord: {Error}")]
    private static partial void LogFailed(ILogger logger, string alert, string error);
}
