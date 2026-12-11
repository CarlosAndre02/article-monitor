using System.Net;
using System.Text.Json;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.Infrastructure.Alerts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class DiscordWebhookAlertsTests
{
    private const string Token = "webhook-secret-token";
    private const string WebhookUrl = "https://discord.com/api/webhooks/123/" + Token;

    private static readonly OpsAlert Alert = new EmbeddingRecoveredAlert(7);

    private readonly StubHandler _handler = new();
    private readonly LogSink _logs = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Posts_the_alert_to_the_webhook_with_no_mention_allowed()
    {
        await Alerts(WebhookUrl).SendAsync(Alert, Ct);

        var request = Assert.Single(_handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(new Uri(WebhookUrl), request.Uri);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal(
            "✅ O embedding voltou a funcionar, depois de 7 falhas seguidas.",
            body.RootElement.GetProperty("content").GetString());
        Assert.Equal(0, body.RootElement.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength());
        Assert.Contains(_logs.Entries, entry => entry.Message == "Alert EmbeddingRecoveredAlert sent to Discord");
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_refused_alert_is_logged_and_never_thrown(HttpStatusCode status)
    {
        _handler.Respond = () => new HttpResponseMessage(status);

        await Alerts(WebhookUrl).SendAsync(Alert, Ct);

        Assert.Contains(_logs.Entries, entry => entry.Level == LogLevel.Warning
            && entry.Message.Contains($"status {(int)status}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_failed_request_is_logged_without_the_address_or_its_token()
    {
        _handler.Respond = () => throw new HttpRequestException($"Connection refused ({WebhookUrl})");

        await Alerts(WebhookUrl).SendAsync(Alert, Ct);

        Assert.Contains(_logs.Entries, entry => entry.Level == LogLevel.Warning
            && entry.Message == "Alert EmbeddingRecoveredAlert not sent to Discord: HttpRequestException");
        Assert.DoesNotContain(_logs.Entries, entry => entry.Message.Contains(Token, StringComparison.Ordinal)
            || entry.Exception?.ToString().Contains(Token, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Shutting_down_never_throws()
    {
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();

        await Alerts(WebhookUrl).SendAsync(Alert, stopped.Token);
    }

    [Fact]
    public async Task Without_a_webhook_nothing_is_sent()
    {
        await Alerts(webhookUrl: null).SendAsync(Alert, Ct);
        await Alerts(webhookUrl: " ").SendAsync(Alert, Ct);

        Assert.Empty(_handler.Requests);
    }

    [Theory]
    [InlineData("http://discord.com/api/webhooks/1/token")]
    [InlineData("https://discord.com.evil.example/api/webhooks/1/token")]
    [InlineData("https://evil.example/api/webhooks/1/token")]
    [InlineData("https://discord.com/api/channels/1")]
    [InlineData("https://discord.com:8443/api/webhooks/1/token")]
    [InlineData("discord.com/api/webhooks/1/token")]
    public void Any_address_but_a_discord_webhook_does_not_start(string webhookUrl)
    {
        var error = Assert.Throws<OptionsValidationException>(() => Alerts(webhookUrl));

        Assert.DoesNotContain(webhookUrl, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/token")]
    [InlineData("https://discordapp.com/api/webhooks/1/token?thread_id=2")]
    [InlineData("https://ptb.discord.com/api/webhooks/1/token")]
    public void A_discord_webhook_is_accepted(string webhookUrl) =>
        Assert.IsNotType<NoOpsAlerts>(Alerts(webhookUrl));

    private IOpsAlerts Alerts(string? webhookUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Alerts:DiscordWebhookUrl"] = webhookUrl })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging(logging => logging.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace))
            .AddOpsAlerts();
        services.AddHttpClient(DiscordWebhookAlerts.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _handler);

        return services.BuildServiceProvider().GetRequiredService<IOpsAlerts>();
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public Func<HttpResponseMessage> Respond { get; set; } =
            () => new HttpResponseMessage(HttpStatusCode.NoContent);

        public List<(HttpMethod Method, Uri? Uri, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri, body));
            return Respond();
        }
    }

    // Every category, so a log of the HTTP client itself would show up too.
    private sealed class LogSink : ILoggerProvider
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new SinkLogger(Entries);

        public void Dispose()
        {
        }

        private sealed class SinkLogger(List<(LogLevel, string, Exception?)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                entries.Add((logLevel, formatter(state, exception), exception));
        }
    }
}
