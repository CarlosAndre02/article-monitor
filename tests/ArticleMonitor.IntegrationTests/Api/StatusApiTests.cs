using System.Net;
using System.Net.Http.Json;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Operations;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.IntegrationTests.Scoring;
using static ArticleMonitor.IntegrationTests.Api.ApiData;

namespace ArticleMonitor.IntegrationTests.Api;

public class StatusApiTests(SqlServerFixture sql)
{
    private const string Route = "/status";

    private static readonly DegradedContentRule ContentRule = new(minArticles: 5, maxRate: 0.2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_anything_collected_everything_is_empty()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var status = await GetStatusAsync(api);

        Assert.Empty(status.Sources);
        Assert.Equal(new KeywordCountsResponse(0, 0, 0), status.Keywords);
        Assert.Equal(0, status.ArticlesAwaitingEmbedding);
    }

    [Fact]
    public async Task Each_source_shows_only_its_latest_run_by_key()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var latest = await api.WithDbAsync(async db =>
        {
            var g1 = await AddSourceAsync(db, "g1");
            await AddSourceAsync(db, "folha");

            var older = CollectionRun.Start(g1, RunTrigger.Scheduled, Now.AddHours(-4));
            older.RecordFailure("Feed: timeout");
            older.Finish(StopReason.EndOfSource, possibleGap: false, ContentRule, Now.AddHours(-4));

            var newer = CollectionRun.Start(g1, RunTrigger.Scheduled, Now);
            for (var i = 0; i < 5; i++) newer.RecordAdded(ContentStatus.LeadOnly);
            newer.Finish(StopReason.ReachedItemCap, possibleGap: true, ContentRule, Now.AddMinutes(2));

            db.CollectionRuns.AddRange(older, newer);
            await db.SaveChangesAsync(Ct);
            return newer.Id;
        });

        var status = await GetStatusAsync(api);

        Assert.Equal(["folha", "g1"], status.Sources.Select(source => source.Source));
        Assert.Null(status.Sources[0].LastRun);
        Assert.Equal(
            new RunSummaryResponse(latest, "Succeeded", Now, Now.AddMinutes(2), 5, 0, true, true),
            status.Sources[1].LastRun);
    }

    [Fact]
    public async Task Counts_the_keywords_by_status()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        await AddReadyKeywordAsync(api, "Selic");
        await RegisterAsync(api, "IPCA");
        var failed = await (await RegisterAsync(api, "Dólar")).Content.ReadFromJsonAsync<KeywordResponse>(Ct);
        await api.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = (await keywords.FindAsync(failed!.Id, Ct))!;
            for (var attempt = 0; attempt < Keyword.MaxGenerationAttempts; attempt++)
            {
                keyword.TryBeginAttempt(Now.AddDays(attempt));
                keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now.AddDays(attempt));
            }

            return await keywords.TrySaveAsync(keyword, Ct);
        });

        var status = await GetStatusAsync(api);

        Assert.Equal(new KeywordCountsResponse(Ready: 1, Pending: 1, Failed: 1), status.Keywords);
    }

    [Fact]
    public async Task Counts_the_articles_after_the_newest_embedded_one()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(api, "Selic");
        var ids = await AddScoredArticlesAsync(api, keywordId, null, null, null);
        await api.WithDbAsync(async db =>
        {
            db.ArticleEmbeddings.Add(ArticleEmbedding.Record(ids[0], ScoringData.Vector(axis: 0), "fake/embedder"));
            return await db.SaveChangesAsync(Ct);
        });

        var status = await GetStatusAsync(api);

        Assert.Equal(2, status.ArticlesAwaitingEmbedding);
    }

    [Fact]
    public async Task Needs_the_key()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        using var anonymous = api.CreateClient(apiKey: null);

        var response = await anonymous.GetAsync(Route, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<StatusResponse> GetStatusAsync(TestApi api) =>
        (await api.Client.GetFromJsonAsync<StatusResponse>(Route, Ct))!;

    private static async Task<int> AddSourceAsync(ArticleMonitorDbContext db, string key)
    {
        var source = Source.Register(SourceKey.From(key), key);
        db.Sources.Add(source);
        await db.SaveChangesAsync(Ct);
        return source.Id;
    }

}
