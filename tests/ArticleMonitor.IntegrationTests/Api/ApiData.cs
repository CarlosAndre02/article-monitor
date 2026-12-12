using System.Net.Http.Json;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Api;

/// <summary>
/// States only the worker produces (a term cloud, articles, their scores), set up in the API's database.
/// </summary>
internal static class ApiData
{
    public const string KeywordsRoute = "/keywords";
    public const string SourceName = "fake";

    // The stored explanation: "Selic" once in the title and twice in the body.
    public const string Matches = """[{"Term":"Selic","Title":1,"Lead":0,"Body":2}]""";

    public static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> RegisterAsync(TestApi api, string text) =>
        api.Client.PostAsJsonAsync(KeywordsRoute, new RegisterKeywordRequest(text, null), Ct);

    public static async Task<int> AddReadyKeywordAsync(TestApi api, string text)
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
    /// One article per relevance, in id order, each scored for the keyword with a lexical 0.60, a semantic 0.90 and
    /// <see cref="Matches"/>; a null relevance leaves its article unscored.
    /// </summary>
    public static Task<long[]> AddScoredArticlesAsync(TestApi api, int keywordId, params decimal?[] relevances) =>
        api.WithDbAsync(async db =>
        {
            var sourceId = await SourceIdAsync(db);
            var ids = new List<long>();
            foreach (var relevance in relevances)
            {
                var article = NewArticle(sourceId, await db.Articles.CountAsync(Ct));
                db.Articles.Add(article);
                await db.SaveChangesAsync(Ct);
                ids.Add(article.Id);

                if (relevance is null) continue;
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO ArticleKeywordScores (KeywordId, ArticleId, Relevance, Lexical, Semantic, Matches)
                    VALUES ({keywordId}, {article.Id}, {relevance}, 0.60, 0.90, {Matches})
                    """,
                    Ct);
            }

            return ids.ToArray();
        });

    /// <summary>Moves the keyword's scoring cursor, as the worker does once it scored the articles.</summary>
    public static Task ScoreThroughAsync(TestApi api, int keywordId, long articleId) =>
        api.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = (await keywords.FindAsync(keywordId, Ct))!;
            keyword.AdvanceScoring(articleId);
            return await keywords.TrySaveAsync(keyword, Ct);
        });

    private static async Task<int> SourceIdAsync(ArticleMonitorDbContext db)
    {
        var key = SourceKey.From(SourceName);
        if (await db.Sources.SingleOrDefaultAsync(source => source.Key == key, Ct) is { } existing)
            return existing.Id;

        var source = Source.Register(key, key.Value);
        db.Sources.Add(source);
        await db.SaveChangesAsync(Ct);
        return source.Id;
    }

    private static Article NewArticle(int sourceId, int index)
    {
        var lead = $"Lead {index}: " + string.Concat(Enumerable.Repeat("juros altos, ", 30));
        ArticleHeadline.TryCreate($"Título {index}", lead, Now.AddMinutes(-1), out var headline);
        CanonicalUrl.TryCreate($"https://news.example/{index}", out var url);
        return Article.Collect(sourceId, url!, headline!, "pt-BR", $"Texto {index}.", Now);
    }
}
