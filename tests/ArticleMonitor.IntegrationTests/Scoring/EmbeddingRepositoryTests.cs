using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.IntegrationTests.Collection;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Scoring;

public class EmbeddingRepositoryTests(SqlServerFixture sql)
{
    private const string Model = "fake/embedder@256";
    private const string OtherModel = "other/embedder@256";

    private static readonly DateTimeOffset Now = ScoringData.Now;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_keyword_embedding_is_stored_as_a_vector_and_read_back_unchanged()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await ScoringData.AddReadyKeywordAsync(app);
        var embedding = Spread();

        var saved = await app.WithDbAsync(async db =>
        {
            var repository = new EmbeddingRepository(db);
            var keyword = Assert.Single(await repository.ListKeywordsToEmbedAsync(Model, Ct));
            keyword.CompleteEmbedding(embedding, Model);
            return await repository.TrySaveKeywordAsync(keyword, Ct);
        });

        Assert.Equal(SaveKeywordResult.Saved, saved);
        var stored = await app.WithDbAsync(db =>
            db.Keywords.AsNoTracking().SingleAsync(keyword => keyword.Id == keywordId, Ct));
        Assert.Equal(Model, stored.EmbeddingModel);
        AssertSameVector(embedding, stored.Embedding);
    }

    [Fact]
    public async Task Only_ready_keywords_without_an_embedding_of_the_model_are_listed()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await app.WithDbAsync(db => new KeywordRepository(db).TryAddAsync(
            Keyword.Register(KeywordText.From("Pendente"), null, Now), Ct));
        await EmbedKeywordAsync(app, await ScoringData.AddReadyKeywordAsync(app, "Selic"), Model);
        var otherModelId = await ScoringData.AddReadyKeywordAsync(app, "Dengue");
        await EmbedKeywordAsync(app, otherModelId, OtherModel);
        var notEmbeddedId = await ScoringData.AddReadyKeywordAsync(app, "Câmbio");

        var keywords = await app.WithDbAsync(db => new EmbeddingRepository(db).ListKeywordsToEmbedAsync(Model, Ct));

        Assert.Equal([otherModelId, notEmbeddedId], keywords.Select(keyword => keyword.Id));
    }

    [Fact]
    public async Task A_keyword_removed_during_embedding_discards_its_embedding()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var keywordId = await ScoringData.AddReadyKeywordAsync(app);

        var saved = await app.WithDbAsync(async db =>
        {
            var repository = new EmbeddingRepository(db);
            var keyword = Assert.Single(await repository.ListKeywordsToEmbedAsync(Model, Ct));
            await app.WithDbAsync(other => new KeywordRepository(other).RemoveAsync(keywordId, Ct));

            keyword.CompleteEmbedding(Spread(), Model);
            return await repository.TrySaveKeywordAsync(keyword, Ct);
        });

        Assert.Equal(SaveKeywordResult.Stale, saved);
    }

    [Fact]
    public async Task Article_embeddings_are_stored_as_vectors_and_read_back_unchanged()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var articleId = (await ScoringData.AddArticlesAsync(app, Now))[0];
        var embedding = Spread();

        var saved = await SaveArticlesAsync(app, ArticleEmbedding.Record(articleId, embedding, Model));

        Assert.Equal(SaveKeywordResult.Saved, saved);
        var stored = await app.WithDbAsync(db => db.ArticleEmbeddings.AsNoTracking().SingleAsync(Ct));
        Assert.Equal((articleId, Model), (stored.ArticleId, stored.Model));
        AssertSameVector(embedding, stored.Vector);
    }

    [Fact]
    public async Task Articles_are_listed_above_the_last_one_embedded_with_the_model_within_the_window()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var ids = await ScoringData.AddArticlesAsync(app, Now.AddDays(-61), Now, Now, Now);
        await SaveArticlesAsync(
            app,
            ArticleEmbedding.Record(ids[1], ScoringData.Vector(axis: 0), Model),
            ArticleEmbedding.Record(ids[2], ScoringData.Vector(axis: 0), OtherModel));

        Assert.Equal([ids[2], ids[3]], await ListArticleIdsAsync(app, Model, count: 10));
        Assert.Equal([ids[3]], await ListArticleIdsAsync(app, OtherModel, count: 10));
        Assert.Equal([ids[1], ids[2]], await ListArticleIdsAsync(app, "new/embedder@256", count: 2));
    }

    [Fact]
    public async Task An_article_is_listed_with_the_text_it_is_embedded_from()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var articleId = (await ScoringData.AddArticlesAsync(app, Now))[0];

        var articles = await app.WithDbAsync(db =>
            new EmbeddingRepository(db).ListArticlesToEmbedAsync(Model, Now.AddDays(-60), count: 10, Ct));

        Assert.Equal([new(articleId, "Título 0", null, Now)], articles);
    }

    [Fact]
    public async Task An_embedding_of_another_model_is_replaced()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var articleId = (await ScoringData.AddArticlesAsync(app, Now))[0];
        await SaveArticlesAsync(app, ArticleEmbedding.Record(articleId, ScoringData.Vector(axis: 0), OtherModel));

        var saved = await SaveArticlesAsync(
            app, ArticleEmbedding.Record(articleId, ScoringData.Vector(axis: 1), Model));

        Assert.Equal(SaveKeywordResult.Saved, saved);
        var stored = await app.WithDbAsync(db => db.ArticleEmbeddings.AsNoTracking().SingleAsync(Ct));
        Assert.Equal((Model, ScoringData.Vector(axis: 1)), (stored.Model, stored.Vector));
    }

    [Fact]
    public async Task An_article_removed_during_embedding_discards_the_batch()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var ids = await ScoringData.AddArticlesAsync(app, Now, Now);
        await app.WithDbAsync(db => db.Articles.Where(article => article.Id == ids[1]).ExecuteDeleteAsync(Ct));

        var saved = await SaveArticlesAsync(
            app,
            ArticleEmbedding.Record(ids[0], ScoringData.Vector(axis: 0), Model),
            ArticleEmbedding.Record(ids[1], ScoringData.Vector(axis: 0), Model));

        Assert.Equal(SaveKeywordResult.Stale, saved);
        Assert.Equal(0, await app.WithDbAsync(db => db.ArticleEmbeddings.CountAsync(Ct)));
    }

    [Fact]
    public async Task Removing_an_article_removes_its_embedding()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var articleId = (await ScoringData.AddArticlesAsync(app, Now))[0];
        await SaveArticlesAsync(app, ArticleEmbedding.Record(articleId, ScoringData.Vector(axis: 0), Model));

        await app.WithDbAsync(db => db.Articles.Where(article => article.Id == articleId).ExecuteDeleteAsync(Ct));

        Assert.Equal(0, await app.WithDbAsync(db => db.ArticleEmbeddings.CountAsync(Ct)));
    }

    /// <summary>Every value different, so a value moved or rounded away shows.</summary>
    private static Embedding Spread() =>
        Embedding.From(Enumerable.Range(1, Embedding.Dimensions).Select(index => index * 0.37f - 40f).ToArray());

    // A stored vector is normalized again when read, which may move a value by its last bit.
    private static void AssertSameVector(Embedding expected, Embedding? actual)
    {
        Assert.NotNull(actual);
        Assert.All(
            expected.Values.ToArray().Zip(actual.Values.ToArray()),
            pair => Assert.Equal(pair.First, pair.Second, tolerance: 1e-6f));
    }

    private static Task EmbedKeywordAsync(TestApplication app, int keywordId, string model) =>
        app.WithDbAsync(async db =>
        {
            var keyword = await db.Keywords.SingleAsync(keyword => keyword.Id == keywordId, Ct);
            keyword.CompleteEmbedding(ScoringData.Vector(axis: 0), model);
            await db.SaveChangesAsync(Ct);
        });

    private static Task<SaveKeywordResult> SaveArticlesAsync(
        TestApplication app, params ArticleEmbedding[] embeddings) =>
        app.WithDbAsync(db => new EmbeddingRepository(db).TrySaveArticlesAsync(embeddings, Ct));

    private static async Task<long[]> ListArticleIdsAsync(TestApplication app, string model, int count) =>
        (await app.WithDbAsync(db =>
            new EmbeddingRepository(db).ListArticlesToEmbedAsync(model, Now.AddDays(-60), count, Ct)))
        .Select(article => article.Id)
        .ToArray();
}
