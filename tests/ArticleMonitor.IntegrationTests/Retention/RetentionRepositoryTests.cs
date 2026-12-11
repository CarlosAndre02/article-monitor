using ArticleMonitor.Application.Retention;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.IntegrationTests.Collection;
using ArticleMonitor.IntegrationTests.Scoring;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Retention;

public class RetentionRepositoryTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = ScoringData.Now;

    private const string Model = "fake/embedder@256";

    private const decimal MinRelevance = 0.6m;

    private static readonly RelevanceWeights Weights = RelevanceWeights.From(0.5, 0.12, 0.40);

    private static readonly ScoringTerm[] Cloud = [ScoringTerm.ForKeyword("IPCA", ["ipca"])];

    private static readonly ExpiryCriteria Criteria = new(
        ContentCutoff: Now.AddDays(-14), RelevantContentCutoff: Now.AddDays(-21), MinRelevance, long.MaxValue);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Articles_relevant_to_no_keyword_lose_text_and_embedding_after_the_window()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await ScoringData.AddReadyKeywordAsync(app);
        var old = Now.AddDays(-15);
        var ids = await AddEmbeddedArticlesAsync(app, old, old, old, Now.AddDays(-13));
        await SaveScoresAsync(app, Relevant(ids[1], keywordId), NotRelevant(ids[2], keywordId));

        var expired = await ExpireAsync(app, Criteria);

        Assert.Equal(2, expired);
        var articles = await ArticlesAsync(app);
        Assert.Equal(
            [
                (ids[0], ContentStatus.Expired, false),
                (ids[1], ContentStatus.Full, true),
                (ids[2], ContentStatus.Expired, false),
                (ids[3], ContentStatus.Full, true),
            ],
            articles.Select(article => (article.Id, article.ContentStatus, article.Content is not null)));
        Assert.Equal(["Título 0", "Título 1", "Título 2", "Título 3"], articles.Select(article => article.Title));
        Assert.Equal([ids[1], ids[3]], await EmbeddedIdsAsync(app));
        Assert.Equal(2, await app.WithDbAsync(db => db.ArticleKeywordScores.CountAsync(Ct)));
    }

    [Fact]
    public async Task Relevant_articles_expire_after_the_relevant_grace()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await ScoringData.AddReadyKeywordAsync(app);
        var ids = await AddEmbeddedArticlesAsync(app, Now.AddDays(-22), Now.AddDays(-20));
        await SaveScoresAsync(app, Relevant(ids[0], keywordId), Relevant(ids[1], keywordId));

        Assert.Equal(1, await ExpireAsync(app, Criteria));

        Assert.Equal(
            [ContentStatus.Expired, ContentStatus.Full],
            (await ArticlesAsync(app)).Select(article => article.ContentStatus));
    }

    [Fact]
    public async Task Only_articles_up_to_the_given_one_are_judged()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var ids = await AddEmbeddedArticlesAsync(app, Now.AddDays(-30), Now.AddDays(-30));

        Assert.Equal(1, await ExpireAsync(app, Criteria with { ThroughArticleId = ids[0] }));

        Assert.Equal([ids[1]], await EmbeddedIdsAsync(app));
    }

    [Fact]
    public async Task Expires_at_most_the_given_count_and_never_the_same_article_twice()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await AddEmbeddedArticlesAsync(app, Now.AddDays(-15), Now.AddDays(-15), Now.AddDays(-15));

        Assert.Equal(2, await ExpireAsync(app, Criteria, count: 2));
        Assert.Equal(1, await ExpireAsync(app, Criteria, count: 2));
        Assert.Equal(0, await ExpireAsync(app, Criteria, count: 2));
    }

    [Fact]
    public async Task Only_expired_articles_collected_before_the_cutoff_are_removed_with_their_scores()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await ScoringData.AddReadyKeywordAsync(app);
        var ids = await ScoringData.AddArticlesAsync(app, Now.AddDays(-29), Now.AddDays(-29), Now.AddDays(-27));
        await SaveScoresAsync(app, NotRelevant(ids[0], keywordId), NotRelevant(ids[1], keywordId));
        await ScoringData.ExpireAsync(app, ids[0]);
        await ScoringData.ExpireAsync(app, ids[2]);

        var deleted = await app.WithDbAsync(db =>
            new RetentionRepository(db).DeleteExpiredAsync(Now.AddDays(-28), count: 10, Ct));

        Assert.Equal(1, deleted);
        Assert.Equal([ids[1], ids[2]], (await ArticlesAsync(app)).Select(article => article.Id));
        Assert.Equal(
            [ids[1]],
            await app.WithDbAsync(db => db.ArticleKeywordScores.Select(score => score.ArticleId).ToListAsync(Ct)));
    }

    [Fact]
    public async Task Compacting_the_articles_works_on_the_database_user()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await AddEmbeddedArticlesAsync(app, Now.AddDays(-15));
        await ExpireAsync(app, Criteria);

        await app.WithDbAsync(db => new RetentionRepository(db).CompactAsync(Ct));
    }

    [Fact]
    public async Task An_expired_article_keeping_its_text_is_refused()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var ids = await ScoringData.AddArticlesAsync(app, Now);

        await Assert.ThrowsAnyAsync<SqlException>(() => app.WithDbAsync(db => db.Articles
            .Where(article => article.Id == ids[0])
            .ExecuteUpdateAsync(set => set.SetProperty(article => article.ContentStatus, ContentStatus.Expired), Ct)));
    }

    private static async Task<long[]> AddEmbeddedArticlesAsync(TestApplication app, params DateTimeOffset[] collectedAt)
    {
        var ids = await ScoringData.AddArticlesAsync(app, collectedAt);
        await app.WithDbAsync(db =>
        {
            db.ArticleEmbeddings.AddRange(
                ids.Select(id => ArticleEmbedding.Record(id, ScoringData.Vector(axis: 0), Model)));
            return db.SaveChangesAsync(Ct);
        });
        return ids;
    }

    private static Task<int> ExpireAsync(TestApplication app, ExpiryCriteria criteria, int count = 100) =>
        app.WithDbAsync(db => new RetentionRepository(db).ExpireAsync(criteria, count, Ct));

    private static Task<List<Article>> ArticlesAsync(TestApplication app) =>
        app.WithDbAsync(db => db.Articles.AsNoTracking().OrderBy(article => article.Id).ToListAsync(Ct));

    private static Task<List<long>> EmbeddedIdsAsync(TestApplication app) =>
        app.WithDbAsync(db => db.ArticleEmbeddings
            .OrderBy(embedding => embedding.ArticleId)
            .Select(embedding => embedding.ArticleId)
            .ToListAsync(Ct));

    private static Task SaveScoresAsync(TestApplication app, params ArticleKeywordScore[] scores) =>
        app.WithDbAsync(db => new ScoreRepository(db).TrySaveAsync(scores, Ct));

    // The keyword in the title: at least 0.80.
    private static ArticleKeywordScore Relevant(long articleId, int keywordId) =>
        Score(articleId, keywordId, new ScoringText(["ipca"], [], []), similarity: 0.40);

    // Only in the body, with nothing in common in meaning.
    private static ArticleKeywordScore NotRelevant(long articleId, int keywordId)
    {
        var score = Score(articleId, keywordId, new ScoringText([], [], ["ipca"]), similarity: -1);
        Assert.True(score.Relevance < MinRelevance, $"Relevance {score.Relevance} should be below the threshold.");
        return score;
    }

    private static ArticleKeywordScore Score(long articleId, int keywordId, ScoringText text, double similarity) =>
        ArticleKeywordScore.Record(
            articleId, keywordId, RelevanceScorer.Compose(LexicalScorer.Score(text, Cloud), similarity, Weights));
}
