using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Search;
using static ArticleMonitor.IntegrationTests.Api.ApiData;

namespace ArticleMonitor.IntegrationTests.Api;

public class SearchApiTests(SqlServerFixture sql)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Articles_above_the_threshold_come_newest_first()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.90m, 0.50m, 0.70m, 0.95m);

        var page = await SearchAsync(api, keywordId, "?min=0.7");

        Assert.Equal([articles[3], articles[2], articles[0]], page.Items.Select(item => item.ArticleId));
        Assert.Equal([0.95m, 0.70m, 0.90m], page.Items.Select(item => item.Relevance));
        Assert.Equal(("Selic", 0.7m, (long?)null), (page.Keyword, page.MinRelevance, page.NextAfter));
    }

    [Fact]
    public async Task A_result_carries_the_article_its_scores_and_the_matches()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var articleId = (await AddScoredArticlesAsync(api, keywordId, 0.75m))[0];

        var item = Assert.Single((await SearchAsync(api, keywordId, "")).Items);

        Assert.Equal(
            ("https://news.example/0", "Título 0", SourceName, 0.75m, 0.60m, 0.90m),
            (item.Url, item.Title, item.Source, item.Relevance, item.Lexical, item.Semantic));
        Assert.Equal((Now.AddMinutes(-1), Now), (item.PublishedAt, item.CollectedAt));
        Assert.Equal([new TermMatchResponse("Selic", 1, 0, 2)], item.Matches);
        Assert.Equal(articleId, item.ArticleId);
    }

    [Fact]
    public async Task The_excerpt_is_the_start_of_the_lead()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        await AddScoredArticlesAsync(api, keywordId, 0.75m);

        var excerpt = Assert.Single((await SearchAsync(api, keywordId, "")).Items).Excerpt!;

        Assert.StartsWith("Lead 0: juros", excerpt, StringComparison.Ordinal);
        Assert.EndsWith("…", excerpt, StringComparison.Ordinal);
        Assert.True(excerpt.Length <= 201);
    }

    [Fact]
    public async Task Without_a_threshold_the_configured_default_applies()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.59m, 0.60m);

        var page = await SearchAsync(api, keywordId, "");

        Assert.Equal(0.60m, page.MinRelevance);
        Assert.Equal([articles[1]], page.Items.Select(item => item.ArticleId));
    }

    [Fact]
    public async Task Pages_go_through_every_article_once()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var articles = await AddScoredArticlesAsync(api, keywordId, 0.9m, 0.9m, 0.9m, 0.9m, 0.9m);

        var listed = new List<long>();
        var page = await SearchAsync(api, keywordId, "?limit=2");
        listed.AddRange(page.Items.Select(item => item.ArticleId));
        while (page.NextAfter is { } after)
        {
            page = await SearchAsync(api, keywordId, $"?limit=2&after={after}");
            listed.AddRange(page.Items.Select(item => item.ArticleId));
        }

        Assert.Equal(articles.Reverse(), listed);
    }

    [Fact]
    public async Task Only_the_keywords_own_articles_are_listed()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var selic = await AddReadyKeywordAsync(api, "Selic");
        var ipca = await AddReadyKeywordAsync(api, "IPCA");
        await AddScoredArticlesAsync(api, ipca, 0.9m);

        Assert.Empty((await SearchAsync(api, selic, "")).Items);
    }

    [Fact]
    public async Task An_unknown_keyword_is_not_found()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await api.Client.GetAsync($"{KeywordsRoute}/42/articles", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_keyword_without_a_cloud_is_a_conflict()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var created = await (await RegisterAsync(api, "Selic")).Content.ReadFromJsonAsync<KeywordResponse>(Ct);

        var response = await api.Client.GetAsync($"{KeywordsRoute}/{created!.Id}/articles", Ct);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("?min=-0.01", "min")]
    [InlineData("?min=1.01", "min")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?limit=26", "limit")]
    public async Task Invalid_parameters_are_rejected_naming_them(string query, string field)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");

        var response = await api.Client.GetAsync($"{KeywordsRoute}/{keywordId}/articles{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Searching_needs_the_key()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        using var client = api.CreateClient(apiKey: null);

        var response = await client.GetAsync($"{KeywordsRoute}/{keywordId}/articles", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("INFL", new[] { "Inflação" })]
    [InlineData("in", new[] { "Inflação", "Índice" })]
    [InlineData("indi", new[] { "Índice" })]
    [InlineData("%", new string[0])]
    [InlineData("_n", new string[0])]
    [InlineData("  ", new[] { "Inflação", "Selic", "Índice" })]
    public async Task Keywords_are_searched_by_their_start_ignoring_case_and_accents(string search, string[] found)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        foreach (var text in new[] { "Inflação", "Selic", "Índice" }) await RegisterAsync(api, text);

        var page = await api.Client.GetFromJsonAsync<KeywordPageResponse>(
            $"{KeywordsRoute}?search={Uri.EscapeDataString(search)}", Ct);

        Assert.Equal(found, page!.Items.Select(keyword => keyword.Text));
    }

    [Fact]
    public async Task A_search_longer_than_a_keyword_is_rejected()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await api.Client.GetAsync($"{KeywordsRoute}?search={new string('a', 101)}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty("search", out _));
    }

    private static async Task<RelevantArticlePageResponse> SearchAsync(TestApi api, int keywordId, string query) =>
        (await api.Client.GetFromJsonAsync<RelevantArticlePageResponse>(
            $"{KeywordsRoute}/{keywordId}/articles{query}", Ct))!;

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
}
