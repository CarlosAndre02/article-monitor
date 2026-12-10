using System.Net;
using System.Text;
using System.Text.Json;
using ArticleMonitor.Bot.Api;
using ArticleMonitor.Bot.Delivery;
using ArticleMonitor.Bot.Presentation;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArticleMonitor.UnitTests.Bot;

public class ChannelDeliveryRunTests
{
    private const string Deliveries = "/channels/deliveries";
    private const string Acknowledge = "/keywords/7/channel/deliveries";
    private const string Pause = "/keywords/7/channel/pause";

    private readonly RoutedApi _api = new();
    private readonly FakePublisher _publisher = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task What_is_sent_is_acknowledged_through_its_last_article()
    {
        _api.Due(Delivery("New", articles: 2, through: 2));

        await Run().RunAsync(Ct);

        var sent = Assert.Single(_publisher.Sent);
        Assert.Equal(42UL, sent.ChannelId);
        Assert.Equal(2, sent.Messages.Sum(message => message.Embeds.Count));
        Assert.Equal(
            """{"channelId":42,"kind":"New","throughArticleId":2}""",
            Assert.Single(_api.Posted(Acknowledge)));
    }

    [Fact]
    public async Task An_empty_digest_is_acknowledged_without_a_message()
    {
        _api.Due(Delivery("Digest", articles: 0, through: 0));

        await Run().RunAsync(Ct);

        Assert.Empty(_publisher.Sent);
        Assert.Equal(
            """{"channelId":42,"kind":"Digest","throughArticleId":0}""",
            Assert.Single(_api.Posted(Acknowledge)));
    }

    [Theory]
    [InlineData("ChannelNotFound")]
    [InlineData("NoPermission")]
    public async Task A_channel_that_cannot_be_reached_is_paused_not_acknowledged(string reason)
    {
        _api.Due(Delivery("New", articles: 1, through: 1));
        _publisher.Outcome = Enum.Parse<PublishOutcome>(reason);

        await Run().RunAsync(Ct);

        Assert.Equal($$"""{"channelId":42,"reason":"{{reason}}"}""", Assert.Single(_api.Posted(Pause)));
        Assert.Empty(_api.Posted(Acknowledge));
    }

    [Fact]
    public async Task A_failed_send_is_left_for_the_next_pass()
    {
        _api.Due(Delivery("New", articles: 1, through: 1));
        _publisher.Outcome = PublishOutcome.Failed;

        await Run().RunAsync(Ct);

        Assert.Empty(_api.Posted(Acknowledge));
        Assert.Empty(_api.Posted(Pause));
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_api_is_unavailable()
    {
        _api.Unavailable = true;

        await Run().RunAsync(Ct);

        Assert.Empty(_publisher.Sent);
    }

    private ChannelDeliveryRun Run() =>
        new(
            new ArticleMonitorApiClient(
                new HttpClient(_api) { BaseAddress = new Uri("http://localhost:5080/") },
                NullLogger<ArticleMonitorApiClient>.Instance),
            _publisher,
            NullLogger<ChannelDeliveryRun>.Instance);

    private static string Delivery(string kind, int articles, long through)
    {
        var items = Enumerable.Range(1, articles).Select(id => $$"""
            {"articleId":{{id}},"url":"https://news.example/{{id}}","title":"Título {{id}}","source":"g1",
             "collectedAt":"2026-12-10T12:00:00Z","relevance":0.8,"lexical":0.7,"semantic":0.9,"matches":[]}
            """);
        return $$"""
            {"keywordId":7,"keyword":"Selic","channelId":42,"minRelevance":0.7,"kind":"{{kind}}",
             "items":[{{string.Join(',', items)}}],"throughArticleId":{{through}}}
            """;
    }

    private sealed class FakePublisher : IChannelPublisher
    {
        public PublishOutcome Outcome { get; set; } = PublishOutcome.Sent;

        public List<(ulong ChannelId, IReadOnlyList<Reply> Messages)> Sent { get; } = [];

        public Task<PublishOutcome> PublishAsync(
            ulong channelId, IReadOnlyList<Reply> messages, CancellationToken cancellationToken)
        {
            if (Outcome == PublishOutcome.Sent) Sent.Add((channelId, messages));
            return Task.FromResult(Outcome);
        }
    }

    /// <summary>The API's channel routes: the deliveries due, and a 204 for every POST, whose body is kept.</summary>
    private sealed class RoutedApi : HttpMessageHandler
    {
        private readonly List<(string Path, string Body)> _posts = [];
        private string _due = "[]";

        public bool Unavailable { get; set; }

        public void Due(params string[] deliveries) => _due = $"[{string.Join(',', deliveries)}]";

        // Compact, so the expected bodies can be written on one line.
        public IEnumerable<string> Posted(string path) =>
            _posts.Where(post => post.Path == path)
                .Select(post => JsonSerializer.Serialize(JsonDocument.Parse(post.Body).RootElement));

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Unavailable) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Get && path == Deliveries)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_due, Encoding.UTF8, "application/json"),
                };
            }

            _posts.Add((path, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
