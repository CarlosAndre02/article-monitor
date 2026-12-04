using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Resources;

namespace ArticleMonitor.Infrastructure.Observability;

public static class Telemetry
{
    // Standard OpenTelemetry setting; the exporter reads it and the other OTEL_EXPORTER_OTLP_* from configuration.
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// Sends the logs, with their structured fields and scopes, to an OTLP collector when one is configured.
    /// Without it, logs go to the console only.
    /// </summary>
    /// <param name="serviceName">Tells the processes apart in the collector (<c>service.name</c>).</param>
    public static IHostApplicationBuilder AddTelemetry(this IHostApplicationBuilder builder, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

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
