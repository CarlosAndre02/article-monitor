using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;
using static ArticleMonitor.IntegrationTests.Api.ApiData;

namespace ArticleMonitor.IntegrationTests.Api;

public class ChannelApiTests(SqlServerFixture sql)
{
    private const ulong Channel = 1_234_567_890_123_456_789;
    private const ulong OtherChannel = 987_654_321_098_765_432;
    private const string Deliveries = "/channels/deliveries";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Linking_without_a_threshold_uses_the_default()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");

        var linked = await LinkAsync(api, keywordId, Channel, min: null);

        Assert.Equal((Channel, 0.70m, (DateTimeOffset?)null, (string?)null),
            (linked.ChannelId, linked.MinRelevance, linked.PausedAt, linked.PauseReason));
    }

    [Fact]
    public async Task Linking_an_unknown_keyword_is_not_found()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await PutLinkAsync(api, 42, new LinkChannelRequest(Channel, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(0UL, null, "channelId")]
    [InlineData(Channel, 1.01, "minRelevance")]
    [InlineData(Channel, -0.01, "minRelevance")]
    public async Task Invalid_links_are_rejected_naming_the_field(ulong channelId, double? min, string field)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");

        var response = await PutLinkAsync(api, keywordId, new LinkChannelRequest(channelId, (decimal?)min));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty(field, out _));
    }

    [Fact]
    public async Task The_digest_waits_until_the_keyword_is_scored_through_the_link()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.9m, null);
        await ScoreThroughAsync(api, keywordId, articles[0]);
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        Assert.Empty(await DueAsync(api));

        await ScoreThroughAsync(api, keywordId, articles[1]);
        var digest = Assert.Single(await DueAsync(api));
        Assert.Equal(("Digest", "Selic", Channel, articles[1]),
            (digest.Kind, digest.Keyword, digest.ChannelId, digest.ThroughArticleId));
    }

    [Fact]
    public async Task The_digest_holds_the_most_relevant_articles_up_to_the_link()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        decimal?[] relevances = [0.71m, 0.99m, 0.5m, 0.8m, 0.8m, 0.9m, 0.95m, 0.75m, 0.72m, 0.73m, 0.74m, 0.76m];
        var before = await AddScoredArticlesAsync(api, keywordId, relevances);
        await LinkAsync(api, keywordId, Channel, min: 0.7m);
        var after = await AddScoredArticlesAsync(api, keywordId, 1m);
        await ScoreThroughAsync(api, keywordId, after[0]);

        var digest = Assert.Single(await DueAsync(api));

        // The ten most relevant up to the link, the newest first on a tie; 0.5 is below it, 0.71 is the eleventh.
        Assert.Equal(
            [1, 6, 5, 4, 3, 11, 7, 10, 9, 8],
            digest.Items.Select(item => Array.IndexOf(before, item.ArticleId)));
        Assert.DoesNotContain(after[0], digest.Items.Select(item => item.ArticleId));
    }

    [Fact]
    public async Task A_digest_with_nothing_to_send_is_still_due_so_it_can_be_acknowledged()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        var digest = Assert.Single(await DueAsync(api));

        Assert.Equal(("Digest", 0L), (digest.Kind, digest.ThroughArticleId));
        Assert.Empty(digest.Items);
    }

    [Fact]
    public async Task After_the_digest_the_new_articles_above_the_threshold_come_oldest_first_until_acknowledged()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);
        await AcknowledgeAsync(api, keywordId, Channel, "Digest", 0);
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.8m, 0.6m, 0.9m);

        var fresh = Assert.Single(await DueAsync(api));
        Assert.Equal(("New", articles[2]), (fresh.Kind, fresh.ThroughArticleId));
        Assert.Equal([articles[0], articles[2]], fresh.Items.Select(item => item.ArticleId));
        Assert.Equal(fresh, Assert.Single(await DueAsync(api)), DeliveryComparer.Instance);

        await AcknowledgeAsync(api, keywordId, Channel, "New", fresh.ThroughArticleId);
        Assert.Empty(await DueAsync(api));

        var next = await AddScoredArticlesAsync(api, keywordId, 0.7m);
        Assert.Equal([next[0]], Assert.Single(await DueAsync(api)).Items.Select(item => item.ArticleId));
    }

    [Fact]
    public async Task A_delivery_not_due_or_for_another_channel_is_a_conflict()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        var beforeDigest = await PostAckAsync(api, keywordId, Channel, "New", 1);
        var elsewhere = await PostAckAsync(api, keywordId, OtherChannel, "Digest", 0);
        await AcknowledgeAsync(api, keywordId, Channel, "Digest", 0);
        var twice = await PostAckAsync(api, keywordId, Channel, "Digest", 0);

        Assert.All(
            [beforeDigest, elsewhere, twice],
            response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
    }

    [Fact]
    public async Task The_delivery_cursor_never_goes_back()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);
        await AcknowledgeAsync(api, keywordId, Channel, "Digest", 0);
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.8m, 0.8m);
        await AcknowledgeAsync(api, keywordId, Channel, "New", articles[1]);

        var back = await PostAckAsync(api, keywordId, Channel, "New", articles[0]);

        Assert.Equal(HttpStatusCode.Conflict, back.StatusCode);
        Assert.Empty(await DueAsync(api));
    }

    [Fact]
    public async Task A_paused_channel_is_due_nothing_until_the_keyword_is_linked_again()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        var paused = await api.Client.PostAsJsonAsync(
            $"{KeywordsRoute}/{keywordId}/channel/pause", new PauseChannelRequest(Channel, "NoPermission"), Ct);

        Assert.Equal(HttpStatusCode.NoContent, paused.StatusCode);
        Assert.Empty(await DueAsync(api));
        Assert.Equal("NoPermission", (await KeywordAsync(api, keywordId)).Channel!.PauseReason);

        var resumed = await LinkAsync(api, keywordId, Channel, min: 0.7m);
        Assert.Null(resumed.PausedAt);
        Assert.Equal("Digest", Assert.Single(await DueAsync(api)).Kind);
    }

    [Fact]
    public async Task Linking_the_same_channel_again_keeps_what_it_was_sent()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);
        await AcknowledgeAsync(api, keywordId, Channel, "Digest", 0);
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.8m, 0.6m);
        await AcknowledgeAsync(api, keywordId, Channel, "New", articles[0]);

        await LinkAsync(api, keywordId, Channel, min: 0.5m);

        var due = Assert.Single(await DueAsync(api));
        Assert.Equal(("New", 0.5m), (due.Kind, due.MinRelevance));
        Assert.Equal([articles[1]], due.Items.Select(item => item.ArticleId));
    }

    [Fact]
    public async Task Linking_another_channel_starts_over_with_a_digest()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);
        await AcknowledgeAsync(api, keywordId, Channel, "Digest", 0);
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.8m);
        await ScoreThroughAsync(api, keywordId, articles[0]);

        await LinkAsync(api, keywordId, OtherChannel, min: 0.7m);

        var digest = Assert.Single(await DueAsync(api));
        Assert.Equal(("Digest", OtherChannel), (digest.Kind, digest.ChannelId));
        Assert.Equal([articles[0]], digest.Items.Select(item => item.ArticleId));
    }

    [Fact]
    public async Task Unlinking_stops_the_deliveries()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        var first = await api.Client.DeleteAsync($"{KeywordsRoute}/{keywordId}/channel", Ct);
        var second = await api.Client.DeleteAsync($"{KeywordsRoute}/{keywordId}/channel", Ct);

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NotFound), (first.StatusCode, second.StatusCode));
        Assert.Empty(await DueAsync(api));
        Assert.Null((await KeywordAsync(api, keywordId)).Channel);
    }

    [Fact]
    public async Task Removing_the_keyword_removes_its_channel()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await LinkAsync(api, keywordId, Channel, min: 0.7m);

        await api.Client.DeleteAsync($"{KeywordsRoute}/{keywordId}", Ct);

        Assert.Empty(await DueAsync(api));
        var ack = await PostAckAsync(api, keywordId, Channel, "Digest", 0);
        Assert.Equal(HttpStatusCode.NotFound, ack.StatusCode);
    }

    [Fact]
    public async Task The_keyword_list_shows_each_channel()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var selic = await AddReadyKeywordAsync(api, "Selic");
        await AddReadyKeywordAsync(api, "IPCA");
        await LinkAsync(api, selic, Channel, min: 0.8m);

        var page = await api.Client.GetFromJsonAsync<KeywordPageResponse>(KeywordsRoute, Ct);

        Assert.Equal(
            [(Channel, 0.8m), null],
            page!.Items.Select(keyword => keyword.Channel is { } channel
                ? (channel.ChannelId, channel.MinRelevance)
                : ((ulong, decimal)?)null));
    }

    [Theory]
    [InlineData("deliveries", """{"channelId":1,"kind":"digest","throughArticleId":0}""", "kind")]
    [InlineData("deliveries", """{"channelId":1,"kind":"0","throughArticleId":0}""", "kind")]
    [InlineData("deliveries", """{"channelId":0,"kind":"Digest","throughArticleId":0}""", "channelId")]
    [InlineData("pause", """{"channelId":1,"reason":"Gone"}""", "reason")]
    [InlineData("pause", """{"channelId":1}""", "reason")]
    public async Task Invalid_deliveries_and_pauses_are_rejected_naming_the_field(
        string route, string body, string field)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        var response = await api.Client.PostAsync($"{KeywordsRoute}/{keywordId}/channel/{route}", content, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty(field, out _));
    }

    [Fact]
    public async Task The_deliveries_need_the_key()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        using var client = api.CreateClient(apiKey: null);

        var response = await client.GetAsync(Deliveries, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Task<HttpResponseMessage> PutLinkAsync(TestApi api, int keywordId, LinkChannelRequest request) =>
        api.Client.PutAsJsonAsync($"{KeywordsRoute}/{keywordId}/channel", request, Ct);

    private static async Task<KeywordChannelResponse> LinkAsync(
        TestApi api, int keywordId, ulong channelId, decimal? min)
    {
        var response = await PutLinkAsync(api, keywordId, new LinkChannelRequest(channelId, min));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<KeywordChannelResponse>(Ct))!;
    }

    private static Task<HttpResponseMessage> PostAckAsync(
        TestApi api, int keywordId, ulong channelId, string kind, long through) =>
        api.Client.PostAsJsonAsync(
            $"{KeywordsRoute}/{keywordId}/channel/deliveries",
            new AcknowledgeDeliveryRequest(channelId, kind, through),
            Ct);

    private static async Task AcknowledgeAsync(
        TestApi api, int keywordId, ulong channelId, string kind, long through)
    {
        var response = await PostAckAsync(api, keywordId, channelId, kind, through);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<ChannelDeliveryResponse[]> DueAsync(TestApi api) =>
        (await api.Client.GetFromJsonAsync<ChannelDeliveryResponse[]>(Deliveries, Ct))!;

    private static async Task<KeywordDetailsResponse> KeywordAsync(TestApi api, int keywordId) =>
        (await api.Client.GetFromJsonAsync<KeywordDetailsResponse>($"{KeywordsRoute}/{keywordId}", Ct))!;

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");

    // The records hold lists, which compare by reference.
    private sealed class DeliveryComparer : IEqualityComparer<ChannelDeliveryResponse>
    {
        public static readonly DeliveryComparer Instance = new();

        public bool Equals(ChannelDeliveryResponse? x, ChannelDeliveryResponse? y) =>
            x is not null && y is not null
            && (x.KeywordId, x.Kind, x.ThroughArticleId) == (y.KeywordId, y.Kind, y.ThroughArticleId)
            && x.Items.Select(item => item.ArticleId).SequenceEqual(y.Items.Select(item => item.ArticleId));

        public int GetHashCode(ChannelDeliveryResponse obj) => HashCode.Combine(obj.KeywordId, obj.ThroughArticleId);
    }
}
