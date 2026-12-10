using OpenTelemetry;
using OpenTelemetry.Resources;

namespace ArticleMonitor.Bot.Observability;

/// <summary>
/// The same setup as the Infrastructure's <c>Telemetry</c>, copied because the bot references only the contracts.
/// </summary>
internal static class Telemetry
{
    // Standard OpenTelemetry setting; the exporter reads it and the other OTEL_EXPORTER_OTLP_* from configuration.
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// Sends the logs to an OTLP collector when one is configured. Without it, logs go to the console only.
    /// </summary>
    public static IHostApplicationBuilder AddTelemetry(this IHostApplicationBuilder builder, string serviceName)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointKey])) return builder;

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithLogging(configureBuilder: null, configureOptions: options =>
            {
                options.IncludeScopes = true;
                options.IncludeFormattedMessage = true;
            })
            .UseOtlpExporter();

        return builder;
    }
}
