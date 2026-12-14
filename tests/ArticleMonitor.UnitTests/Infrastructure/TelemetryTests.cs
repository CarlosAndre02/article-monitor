using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Metrics;
using Telemetry = ArticleMonitor.Infrastructure.Observability.Telemetry;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class TelemetryTests
{
    [Fact]
    public void Exports_metrics_when_a_collector_is_configured()
    {
        using var host = Build(endpoint: "http://localhost:4318");

        Assert.NotNull(host.Services.GetService<MeterProvider>());
    }

    [Fact]
    public void Keeps_no_metric_without_a_collector()
    {
        using var host = Build(endpoint: null);

        Assert.Null(host.Services.GetService<MeterProvider>());
    }

    private static IHost Build(string? endpoint)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["OTEL_EXPORTER_OTLP_ENDPOINT"] = endpoint });
        Telemetry.AddTelemetry(builder, "article-monitor-tests");
        return builder.Build();
    }
}
