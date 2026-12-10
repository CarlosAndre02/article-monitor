using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Search;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Api;

public class SearchApiTests(SqlServerFixture sql)
{
    private const string Keywords = "/keywords";
    private const string SourceName = "fake";

    // The stored explanation: "Selic" once in the title and twice in the body.
    private const string Matches = """[{"Term":"Selic","Title":1,"Lead":0,"Body":2}]""";

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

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

        var response = await api.Client.GetAsync($"{Keywords}/42/articles", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_keyword_without_a_cloud_is_a_conflict()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var created = await (await RegisterAsync(api, "Selic")).Content.ReadFromJsonAsync<KeywordResponse>(Ct);

        var response = await api.Client.GetAsync($"{Keywords}/{created!.Id}/articles", Ct);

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

        var response = await api.Client.GetAsync($"{Keywords}/{keywordId}/articles{query}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty(field, out _));
    }

    [Fact]
    public async Task Searching_needs_the_key()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        using var client = api.CreateClient(apiKey: null);

        var response = await client.GetAsync($"{Keywords}/{keywordId}/articles", Ct);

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
            $"{Keywords}?search={Uri.EscapeDataString(search)}", Ct);

        Assert.Equal(found, page!.Items.Select(keyword => keyword.Text));
    }

    [Fact]
    public async Task A_search_longer_than_a_keyword_is_rejected()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await api.Client.GetAsync($"{Keywords}?search={new string('a', 101)}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty("search", out _));
    }

    private static async Task<int> AddReadyKeywordAsync(TestApi api, string text)
    {
        var created = await (await RegisterAsync(api, text)).Content.ReadFromJsonAsync<KeywordResponse>(Ct);
        await api.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = (await keywords.FindAsync(created!.Id, Ct))!;
            keyword.TryBeginAttempt(Now);
            Assert.True(TermCloud.TryCreate(
                keyword.ToText(), [new("juros", TermKind.Related, 0.6m)], out var cloud));
            keyword.CompleteGeneration(cloud, "fake/model", Now);
            return await keywords.TrySaveAsync(keyword, Ct);
        });
        return created!.Id;
    }

    /// <summary>
    /// One article per relevance, in id order, from a new source, each scored for the keyword with a lexical 0.60, a
    /// semantic 0.90 and <see cref="Matches"/>. Called once per test.
    /// </summary>
    private static Task<long[]> AddScoredArticlesAsync(TestApi api, int keywordId, params decimal[] relevances) =>
        api.WithDbAsync(async db =>
        {
            var source = Source.Register(SourceKey.From(SourceName));
            db.Sources.Add(source);
            await db.SaveChangesAsync(Ct);

            var ids = new List<long>();
            foreach (var relevance in relevances)
            {
                var article = NewArticle(source.Id, ids.Count);
                db.Articles.Add(article);
                await db.SaveChangesAsync(Ct);
                ids.Add(article.Id);

                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO ArticleKeywordScores (KeywordId, ArticleId, Relevance, Lexical, Semantic, Matches)
                    VALUES ({keywordId}, {article.Id}, {relevance}, 0.60, 0.90, {Matches})
                    """,
                    Ct);
            }

            return ids.ToArray();
        });

    private static Article NewArticle(int sourceId, int index)
    {
        var lead = $"Lead {index}: " + string.Concat(Enumerable.Repeat("juros altos, ", 30));
        ArticleHeadline.TryCreate($"Título {index}", lead, Now.AddMinutes(-1), out var headline);
        CanonicalUrl.TryCreate($"https://news.example/{index}", out var url);
        return Article.Collect(sourceId, url!, headline!, "pt-BR", $"Texto {index}.", Now);
    }

    private static Task<HttpResponseMessage> RegisterAsync(TestApi api, string text) =>
        api.Client.PostAsJsonAsync(Keywords, new RegisterKeywordRequest(text, null), Ct);

    private static async Task<RelevantArticlePageResponse> SearchAsync(TestApi api, int keywordId, string query) =>
        (await api.Client.GetFromJsonAsync<RelevantArticlePageResponse>(
            $"{Keywords}/{keywordId}/articles{query}", Ct))!;

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
}
