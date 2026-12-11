using ArticleMonitor.Application.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.Infrastructure.Alerts;

public static class AlertsDependencyInjection
{
    // An alert is short; a webhook that takes longer is not going to answer.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The alerts of the worker, to a Discord webhook when <c>Alerts:DiscordWebhookUrl</c> is set, and nowhere
    /// otherwise.
    /// </summary>
    public static IServiceCollection AddOpsAlerts(this IServiceCollection services)
    {
        services.AddOptions<AlertsOptions>()
            .BindConfiguration(AlertsOptions.SectionName)
            .Validate(
                options => options.HasValidWebhook(),
                "Alerts:DiscordWebhookUrl must be a Discord webhook (https://discord.com/api/webhooks/...).")
            .ValidateOnStart();

        // Apart from the collector's pipeline, which is made for the sources. The loggers go because they would
        // write the URL, and its token, to the logs.
        services.AddHttpClient(DiscordWebhookAlerts.HttpClientName, client => client.Timeout = Timeout)
            .RemoveAllLoggers();

        services.AddSingleton<IOpsAlerts>(provider =>
            provider.GetRequiredService<IOptions<AlertsOptions>>().Value.IsEnabled
                ? ActivatorUtilities.CreateInstance<DiscordWebhookAlerts>(provider)
                : new NoOpsAlerts());

        return services;
    }
}
