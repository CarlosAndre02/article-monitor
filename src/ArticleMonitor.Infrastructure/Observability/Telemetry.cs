using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Resources;

namespace ArticleMonitor.Infrastructure.Observability;

public static class Telemetry
{
    // Standard OpenTelemetry setting; the exporter reads it and the other OTEL_EXPORTER_OTLP_* from configuration.
    private const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    // Meters exported as metrics. A meter the process does not emit (ASP.NET Core in the worker) is ignored.
    private static readonly string[] Meters =
    [
        "System.Runtime", // memory, CPU, GC, thread pool and exceptions of the process
        "ArticleMonitor.*", // the application's own meters, such as the database size
        "System.Net.Http", // outgoing calls by host: the sources, Ollama, Anthropic, the API, the webhook
        "Microsoft.AspNetCore.Hosting", // the API's requests, with duration and status
        "Polly", // retries, timeouts and circuit breakers of the resilience pipelines
    ];

    /// <summary>
    /// Sends the logs, with their structured fields and scopes, and the metrics to an OTLP collector when one is
    /// configured. Without it, logs go to the console only and no metric is kept.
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
            .WithMetrics(metrics => metrics.AddMeter(Meters))
            .UseOtlpExporter();

        return builder;
    }
}
