namespace ArticleMonitor.Infrastructure.Alerts;

/// <summary>Where the alerts go. Without a webhook, the worker runs the same, with no alerts.</summary>
public sealed class AlertsOptions
{
    public const string SectionName = "Alerts";

    private static readonly HashSet<string> DiscordHosts = new(
        ["discord.com", "discordapp.com", "ptb.discord.com", "canary.discord.com"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A Discord webhook of the channel that receives the alerts. A secret: whoever has it posts in the channel, so
    /// it comes from user-secrets or the <c>Alerts__DiscordWebhookUrl</c> environment variable and is never logged.
    /// </summary>
    public string? DiscordWebhookUrl { get; set; }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(DiscordWebhookUrl);

    /// <summary>Empty, or an HTTPS Discord webhook: any other address would receive the alerts.</summary>
    public bool HasValidWebhook() =>
        !IsEnabled
        || (Uri.TryCreate(DiscordWebhookUrl, UriKind.Absolute, out var url)
            && url.Scheme == Uri.UriSchemeHttps
            && url.IsDefaultPort
            && DiscordHosts.Contains(url.Host)
            && url.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal));
}
