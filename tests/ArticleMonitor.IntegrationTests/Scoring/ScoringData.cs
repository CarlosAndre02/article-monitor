using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.IntegrationTests.Collection;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Scoring;

/// <summary>The keywords, articles and embeddings the scoring repositories read.</summary>
internal static class ScoringData
{
    public static readonly DateTimeOffset Now = TestApplication.Start;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A keyword with a one-term cloud: "IPCA".</summary>
    public static async Task<int> AddReadyKeywordAsync(TestApplication app, string text = "Inflação")
    {
        var keyword = Keyword.Register(KeywordText.From(text), null, Now);
        keyword.TryBeginAttempt(Now);
        Assert.True(TermCloud.TryCreate(keyword.ToText(), [new("IPCA", TermKind.Synonym, 0.9m)], out var cloud));
        keyword.CompleteGeneration(cloud, "fake/model", Now);
        await app.WithDbAsync(db => new KeywordRepository(db).TryAddAsync(keyword, Ct));
        return keyword.Id;
    }

    /// <summary>One article per instant, in id order, titled "Título {index}" with no lead.</summary>
    public static async Task<long[]> AddArticlesAsync(TestApplication app, params DateTimeOffset[] collectedAt) =>
        await app.WithDbAsync(async db =>
        {
            var source = Source.Register(SourceKey.From("fake"), "Fake");
            db.Sources.Add(source);
            await db.SaveChangesAsync(Ct);

            var articles = collectedAt.Select((instant, index) => NewArticle(source.Id, index, instant)).ToList();
            foreach (var article in articles)
            {
                db.Articles.Add(article);
                await db.SaveChangesAsync(Ct);
            }

            return articles.Select(article => article.Id).ToArray();
        });

    /// <summary>As the retention leaves an article: no text, expired.</summary>
    public static Task ExpireAsync(TestApplication app, long articleId) =>
        app.WithDbAsync(db => db.Articles
            .Where(article => article.Id == articleId)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(article => article.Content, (string?)null)
                    .SetProperty(article => article.ContentStatus, ContentStatus.Expired),
                Ct));

    /// <summary>A unit vector along one axis: two different axes have similarity 0.</summary>
    public static Embedding Vector(int axis)
    {
        var values = new float[Embedding.Dimensions];
        values[axis] = 1f;
        return Embedding.From(values);
    }

    private static Article NewArticle(int sourceId, int index, DateTimeOffset collectedAt)
    {
        ArticleHeadline.TryCreate($"Título {index}", lead: null, publishedAt: null, out var headline);
        CanonicalUrl.TryCreate($"https://news.example/{index}", out var url);
        return Article.Collect(sourceId, url!, headline!, "pt-BR", $"Texto {index}.", collectedAt);
    }
}
