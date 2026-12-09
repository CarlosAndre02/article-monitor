using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.IntegrationTests.Collection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Scoring;

public class LexicalScoreRepositoryTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = TestApplication.Start;

    private static readonly ScoringTerm[] Cloud =
        [ScoringTerm.ForKeyword("inflação", ["inflacao"]), ScoringTerm.ForKeyword("IPCA", ["ipca"])];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scores_are_saved_with_the_keyword_cursor_and_their_explanation()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(app);
        var articleIds = await AddArticlesAsync(app, Now, Now);

        var saved = await app.WithDbAsync(async db =>
        {
            var repository = new LexicalScoreRepository(db);
            var keyword = Assert.Single(await repository.ListReadyKeywordsAsync(Ct));
            keyword.AdvanceScoring(articleIds[1]);
            return await repository.TrySaveAsync([Record(articleIds[0], keywordId)], Ct);
        });

        Assert.Equal(SaveKeywordResult.Saved, saved);
        var score = await app.WithDbAsync(db => db.ArticleKeywordScores.AsNoTracking().SingleAsync(Ct));
        Assert.Equal((articleIds[0], 0.8m), (score.ArticleId, score.Value));
        Assert.Equal([new TermMatch("IPCA", 1, 0, 0)], score.Matches);
        Assert.Equal(articleIds[1], await CursorAsync(app, keywordId));
    }

    [Fact]
    public async Task Lists_the_articles_after_an_id_within_the_window_in_id_order_with_their_text()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var ids = await AddArticlesAsync(app, Now.AddDays(-61), Now, Now, Now);

        var articles = await app.WithDbAsync(db =>
            new LexicalScoreRepository(db).ListArticlesAsync(ids[1], Now.AddDays(-60), count: 1, Ct));

        var article = Assert.Single(articles);
        Assert.Equal((ids[2], "Título 2", "Texto 2.", "pt-BR"), (
            article.Id, article.Title, article.Content, article.Language));
        Assert.Equal(
            [ids[1], ids[2], ids[3]],
            (await app.WithDbAsync(db =>
                new LexicalScoreRepository(db).ListArticlesAsync(0, Now.AddDays(-60), count: 10, Ct)))
            .Select(listed => listed.Id));
    }

    [Fact]
    public async Task Only_keywords_with_a_cloud_are_listed()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await app.WithDbAsync(db => new KeywordRepository(db).TryAddAsync(
            Keyword.Register(KeywordText.From("Selic"), null, Now), Ct));
        var readyId = await AddReadyKeywordAsync(app);

        var keywords = await app.WithDbAsync(db => new LexicalScoreRepository(db).ListReadyKeywordsAsync(Ct));

        var keyword = Assert.Single(keywords);
        Assert.Equal(readyId, keyword.Id);
        Assert.Equal(["IPCA"], keyword.Terms.Select(term => term.Term));
    }

    [Fact]
    public async Task Removing_a_keyword_or_an_article_removes_its_scores()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(app);
        var articleIds = await AddArticlesAsync(app, Now, Now);
        await SaveAsync(app, Record(articleIds[0], keywordId), Record(articleIds[1], keywordId));

        await app.WithDbAsync(db => db.Articles.Where(article => article.Id == articleIds[0]).ExecuteDeleteAsync(Ct));
        Assert.Equal(1, await CountScoresAsync(app));

        await app.WithDbAsync(db => new KeywordRepository(db).RemoveAsync(keywordId, Ct));
        Assert.Equal(0, await CountScoresAsync(app));
    }

    [Fact]
    public async Task Restarting_deletes_the_keyword_scores_with_its_new_cursor()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(app);
        var otherId = await AddReadyKeywordAsync(app, "Selic");
        var articleIds = await AddArticlesAsync(app, Now);
        await SaveAsync(app, Record(articleIds[0], keywordId), Record(articleIds[0], otherId));

        var restarted = await app.WithDbAsync(async db =>
        {
            var repository = new LexicalScoreRepository(db);
            var keyword = (await repository.ListReadyKeywordsAsync(Ct)).Single(listed => listed.Id == keywordId);
            keyword.RestartScoring(LexicalScorer.Version + 1);
            return await repository.TryRestartAsync(keyword, Ct);
        });

        Assert.Equal(SaveKeywordResult.Saved, restarted);
        Assert.Equal([otherId], await app.WithDbAsync(db =>
            db.ArticleKeywordScores.Select(score => score.KeywordId).ToListAsync(Ct)));
        Assert.Equal((0L, LexicalScorer.Version + 1), await app.WithDbAsync(db =>
            db.Keywords.Where(keyword => keyword.Id == keywordId)
                .Select(keyword => new ValueTuple<long, int>(keyword.ScoredThroughArticleId, keyword.ScoringVersion))
                .SingleAsync(Ct)));
    }

    [Fact]
    public async Task A_keyword_removed_during_scoring_discards_the_batch()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(app);
        var articleIds = await AddArticlesAsync(app, Now);

        var saved = await app.WithDbAsync(async db =>
        {
            var repository = new LexicalScoreRepository(db);
            var keyword = Assert.Single(await repository.ListReadyKeywordsAsync(Ct));
            await app.WithDbAsync(other => new KeywordRepository(other).RemoveAsync(keywordId, Ct));

            keyword.AdvanceScoring(articleIds[0]);
            return await repository.TrySaveAsync([Record(articleIds[0], keywordId)], Ct);
        });

        Assert.Equal(SaveKeywordResult.Stale, saved);
        Assert.Equal(0, await CountScoresAsync(app));
    }

    [Fact]
    public async Task The_database_refuses_a_score_below_the_stored_minimum()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await AddReadyKeywordAsync(app);
        var articleId = (await AddArticlesAsync(app, Now))[0];

        await Assert.ThrowsAsync<SqlException>(() => app.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO ArticleKeywordScores (KeywordId, ArticleId, Value, Matches)
            VALUES ({keywordId}, {articleId}, 0.04, N'[]')
            """,
            Ct)));
    }

    // "IPCA" in the title only: 0.8 by the formula.
    private static ArticleKeywordScore Record(long articleId, int keywordId) =>
        ArticleKeywordScore.Record(
            articleId, keywordId, LexicalScorer.Score(new ScoringText(["ipca"], [], []), Cloud));

    private static async Task<int> AddReadyKeywordAsync(TestApplication app, string text = "Inflação")
    {
        var keyword = Keyword.Register(KeywordText.From(text), null, Now);
        keyword.TryBeginAttempt(Now);
        Assert.True(TermCloud.TryCreate(keyword.ToText(), [new("IPCA", TermKind.Synonym, 0.9m)], out var cloud));
        keyword.CompleteGeneration(cloud, "fake/model", Now);
        await app.WithDbAsync(db => new KeywordRepository(db).TryAddAsync(keyword, Ct));
        return keyword.Id;
    }

    private static async Task<long[]> AddArticlesAsync(TestApplication app, params DateTimeOffset[] collectedAt) =>
        await app.WithDbAsync(async db =>
        {
            var source = Source.Register(SourceKey.From("fake"));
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

    private static Article NewArticle(int sourceId, int index, DateTimeOffset collectedAt)
    {
        ArticleHeadline.TryCreate($"Título {index}", lead: null, publishedAt: null, out var headline);
        CanonicalUrl.TryCreate($"https://news.example/{index}", out var url);
        return Article.Collect(sourceId, url!, headline!, "pt-BR", $"Texto {index}.", collectedAt);
    }

    private static Task SaveAsync(TestApplication app, params ArticleKeywordScore[] scores) =>
        app.WithDbAsync(db => new LexicalScoreRepository(db).TrySaveAsync(scores, Ct));

    private static Task<long> CursorAsync(TestApplication app, int keywordId) =>
        app.WithDbAsync(db => db.Keywords.Where(keyword => keyword.Id == keywordId)
            .Select(keyword => keyword.ScoredThroughArticleId)
            .SingleAsync(Ct));

    private static Task<int> CountScoresAsync(TestApplication app) =>
        app.WithDbAsync(db => db.ArticleKeywordScores.CountAsync(Ct));
}
