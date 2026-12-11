using System.Net;
using System.Text;
using ArticleMonitor.Bot.Api;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Operations;
using ArticleMonitor.Contracts.Search;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArticleMonitor.UnitTests.Bot;

public class ArticleMonitorApiClientTests
{
    private const string Key = "bot-tests-key-0123456789abcdefghij";

    private static readonly Uri BaseUrl = new("http://localhost:5080/");

    private readonly StubHandler _api = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_found_keyword_is_read_from_the_body()
    {
        _api.Answer(
            HttpStatusCode.OK,
            """
            {"id":3,"text":"Selic","status":"Ready","registeredAt":"2026-12-09T12:00:00Z","terms":[],
             "generationAttempts":1}
            """);

        var found = Assert.IsType<ApiResult<KeywordDetailsResponse>.Ok>(await Client().FindKeywordAsync(3, Ct));

        Assert.Equal((3, "Selic", "Ready"), (found.Value.Id, found.Value.Text, found.Value.Status));
        Assert.Equal("/keywords/3", _api.Requests.Single().RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task The_status_is_read_from_its_route()
    {
        _api.Answer(
            HttpStatusCode.OK,
            """
            {"sources":[{"source":"g1","isEnabled":true,"lastRun":null}],
             "keywords":{"ready":2,"pending":1,"failed":0},"articlesAwaitingEmbedding":4}
            """);

        var status = Assert.IsType<ApiResult<StatusResponse>.Ok>(await Client().GetStatusAsync(Ct));

        Assert.Equal(("g1", 2, 4), (status.Value.Sources[0].Source, status.Value.Keywords.Ready,
            status.Value.ArticlesAwaitingEmbedding));
        Assert.Equal("/status", _api.Requests.Single().RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Linking_puts_the_keywords_channel()
    {
        _api.Answer(
            HttpStatusCode.OK,
            """{"channelId":1234567890123456789,"minRelevance":0.7,"linkedAt":"2026-12-10T12:00:00Z"}""");

        var linked = Assert.IsType<ApiResult<KeywordChannelResponse>.Ok>(
            await Client().LinkChannelAsync(3, 1_234_567_890_123_456_789, 0.7m, Ct));

        var request = _api.Requests.Single();
        Assert.Equal((HttpMethod.Put, "/keywords/3/channel"), (request.Method, request.RequestUri!.AbsolutePath));
        Assert.Equal((1_234_567_890_123_456_789UL, 0.7m), (linked.Value.ChannelId, linked.Value.MinRelevance));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, typeof(ApiResult<Done>.NotFound))]
    [InlineData(HttpStatusCode.Conflict, typeof(ApiResult<Done>.Conflict))]
    [InlineData(HttpStatusCode.Accepted, typeof(ApiResult<Done>.Ok))]
    [InlineData(HttpStatusCode.Unauthorized, typeof(ApiResult<Done>.Unavailable))]
    [InlineData(HttpStatusCode.InternalServerError, typeof(ApiResult<Done>.Unavailable))]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, typeof(ApiResult<Done>.Unavailable))]
    public async Task Each_status_becomes_a_result(HttpStatusCode status, Type expected)
    {
        _api.Answer(status, "");

        Assert.IsType(expected, await Client().RequestGenerationAsync(3, Ct));
    }

    [Fact]
    public async Task A_refused_request_names_the_fields()
    {
        _api.Answer(
            HttpStatusCode.BadRequest,
            """{"title":"One or more validation errors occurred.","errors":{"text":["..."],"description":["..."]}}""");

        var invalid = Assert.IsType<ApiResult<KeywordResponse>.Invalid>(
            await Client().RegisterKeywordAsync("", null, Ct));

        Assert.Equal(["text", "description"], invalid.Fields);
    }

    [Fact]
    public async Task A_refused_request_without_errors_names_no_field()
    {
        _api.Answer(HttpStatusCode.BadRequest, "{}");

        var invalid = Assert.IsType<ApiResult<KeywordResponse>.Invalid>(
            await Client().RegisterKeywordAsync("", null, Ct));

        Assert.Empty(invalid.Fields);
    }

    [Fact]
    public async Task A_network_failure_is_unavailable()
    {
        _api.Fail(new HttpRequestException("Connection refused."));

        Assert.IsType<ApiResult<Done>.Unavailable>(await Client().RemoveKeywordAsync(3, Ct));
    }

    [Fact]
    public async Task A_body_that_is_not_the_contract_is_unavailable()
    {
        _api.Answer(HttpStatusCode.OK, "not json");

        Assert.IsType<ApiResult<KeywordPageResponse>.Unavailable>(
            await Client().ListKeywordsAsync(null, 25, null, Ct));
    }

    [Fact]
    public async Task A_deadline_that_passes_is_unavailable()
    {
        _api.Delay = TimeSpan.FromSeconds(10);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        Assert.IsType<ApiResult<KeywordPageResponse>.Unavailable>(
            await Client().ListKeywordsAsync(null, 25, "sel", deadline.Token));
    }

    [Fact]
    public async Task A_search_sends_its_parameters_in_the_invariant_culture()
    {
        _api.Answer(HttpStatusCode.OK, """{"keyword":"Selic","items":[],"minRelevance":0.75}""");

        Assert.IsType<ApiResult<RelevantArticlePageResponse>.Ok>(await Client().SearchAsync(3, 0.75m, 40, 5, Ct));

        Assert.Equal("/keywords/3/articles?min=0.75&limit=5&after=40", _api.Requests.Single().RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task A_keyword_search_is_escaped_and_the_missing_parameters_left_out()
    {
        _api.Answer(HttpStatusCode.OK, """{"items":[]}""");

        await Client().ListKeywordsAsync(null, 25, "inflação & juros", Ct);

        Assert.Equal(
            "/keywords?limit=25&search=infla%C3%A7%C3%A3o%20%26%20juros",
            _api.Requests.Single().RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task The_configured_client_sends_the_key_to_the_base_url()
    {
        _api.Answer(HttpStatusCode.NoContent, "");

        await ConfiguredClient("http://localhost:5080/api").RemoveKeywordAsync(3, Ct);

        var request = _api.Requests.Single();
        Assert.Equal("http://localhost:5080/api/keywords/3", request.RequestUri!.AbsoluteUri);
        Assert.Equal([Key], request.Headers.GetValues("X-Api-Key"));
    }

    [Fact]
    public async Task A_registration_is_not_retried()
    {
        _api.Answer(HttpStatusCode.ServiceUnavailable, "");

        var result = await ConfiguredClient(BaseUrl.AbsoluteUri).RegisterKeywordAsync("Selic", null, Ct);

        Assert.IsType<ApiResult<KeywordResponse>.Unavailable>(result);
        Assert.Single(_api.Requests);
    }

    [Theory]
    [InlineData("https://api.example", true)]
    [InlineData("http://localhost:5080", true)]
    [InlineData("http://127.0.0.1:5080", true)]
    [InlineData("http://api.example", false)]
    [InlineData("ftp://localhost", false)]
    public void Only_https_or_this_machine_carry_the_key(string url, bool safe) =>
        Assert.Equal(safe, new ArticleMonitorApiOptions { BaseUrl = new Uri(url), Key = Key }.HasSafeBaseUrl());

    private ArticleMonitorApiClient Client() =>
        new(new HttpClient(_api) { BaseAddress = BaseUrl }, NullLogger<ArticleMonitorApiClient>.Instance);

    // Through the same registration as the bot, resilience included, with the network replaced by the stub.
    private ArticleMonitorApiClient ConfiguredClient(string baseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ArticleMonitorApi:BaseUrl"] = baseUrl,
                ["ArticleMonitorApi:Key"] = Key,
            })
            .Build();

        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddArticleMonitorApi();
        services.AddHttpClient<ArticleMonitorApiClient>().ConfigurePrimaryHttpMessageHandler(() => _api);

        return services.BuildServiceProvider().GetRequiredService<ArticleMonitorApiClient>();
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private Func<HttpResponseMessage> _answer = () => new HttpResponseMessage(HttpStatusCode.OK);

        public List<HttpRequestMessage> Requests { get; } = [];

        public TimeSpan Delay { get; set; } = TimeSpan.Zero;

        public void Answer(HttpStatusCode status, string body) =>
            _answer = () => new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };

        public void Fail(Exception exception) => _answer = () => throw exception;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            await Task.Delay(Delay, cancellationToken);
            return _answer();
        }
    }
}
