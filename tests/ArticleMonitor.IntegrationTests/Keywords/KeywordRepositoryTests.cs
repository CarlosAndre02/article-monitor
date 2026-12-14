using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Infrastructure.Persistence;
using ArticleMonitor.Infrastructure.Persistence.Queries;
using ArticleMonitor.IntegrationTests.Collection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Keywords;

public class KeywordRepositoryTests(SqlServerFixture sql)
{
    private static readonly DateTimeOffset Now = TestApplication.Start;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_next_due_keyword_is_the_pending_one_waiting_the_longest_never_a_ready_or_failed_one()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await AddAsync(app, "Selic", Now.AddMinutes(-1));
        await AddAsync(app, "Inflação", Now.AddMinutes(-5));
        await AddAsync(app, "Câmbio", Now.AddMinutes(1));
        var ready = await AddAsync(app, "IPCA", Now.AddMinutes(-10));
        await UpdateAsync(app, ready, keyword => Complete(keyword, "IPCA"));
        var failed = await AddAsync(app, "Câmbio real", Now.AddMinutes(-20));
        await UpdateAsync(app, failed, keyword =>
        {
            while (keyword.Status == KeywordStatus.Pending)
            {
                keyword.TryBeginAttempt(Now);
                keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now);
            }
        });

        var next = await app.WithDbAsync(db => new KeywordRepository(db).FindNextDueAsync(Now, Ct));

        Assert.Equal("Inflação", next?.Text);
    }

    [Fact]
    public async Task Nothing_is_due_when_every_pending_keyword_waits_for_later()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await AddAsync(app, "Selic", Now.AddMinutes(1));

        Assert.Null(await app.WithDbAsync(db => new KeywordRepository(db).FindNextDueAsync(Now, Ct)));
    }

    [Fact]
    public async Task A_keyword_due_right_now_is_due_and_a_tie_goes_to_the_first_registered()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        await AddAsync(app, "Selic", Now);
        await AddAsync(app, "Inflação", Now);

        var next = await app.WithDbAsync(db => new KeywordRepository(db).FindNextDueAsync(Now, Ct));

        Assert.Equal("Selic", next?.Text);
    }

    [Fact]
    public async Task A_generated_cloud_is_stored_with_its_terms()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var id = await AddAsync(app, "Inflação", Now);

        var saved = await UpdateAsync(
            app, id, keyword => Complete(keyword, "Inflação", "ollama/qwen3.5:4b"));
        var details = await app.WithDbAsync(db => new KeywordQueries(db).FindAsync(id, Ct));

        Assert.Equal(SaveKeywordResult.Saved, saved);
        Assert.Equal("Ready", details!.Keyword.Status.ToString());
        Assert.Equal(
            [("IPCA", TermKind.Synonym, (decimal?)0.9m), ("Copom", TermKind.Related, 0.6m),
                ("inflação cósmica", TermKind.Negative, null)],
            details.Terms.Select(term => (term.Term, term.Kind, term.Weight)));
        Assert.Equal(("ollama/qwen3.5:4b", Now), (details.CloudModel, details.CloudGeneratedAt));
    }

    [Fact]
    public async Task A_keyword_removed_during_its_generation_discards_the_result()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var id = await AddAsync(app, "Inflação", Now);

        var saved = await app.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = await keywords.FindAsync(id, Ct);
            await app.WithDbAsync(other => new KeywordRepository(other).RemoveAsync(id, Ct));

            Complete(keyword!, "Inflação");
            return await keywords.TrySaveAsync(keyword!, Ct);
        });

        Assert.Equal(SaveKeywordResult.Stale, saved);
        Assert.Equal(0, await CountTermsAsync(app));
    }

    [Fact]
    public async Task A_generation_requested_again_meanwhile_wins_over_the_running_one()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var id = await AddAsync(app, "Inflação", Now);

        var saved = await app.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = await keywords.FindAsync(id, Ct);
            await UpdateAsync(app, id, again => again.TryRequestGeneration(Now.AddMinutes(1)));

            keyword!.TryBeginAttempt(Now);
            keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now);
            var result = await keywords.TrySaveAsync(keyword, Ct);
            return (result, Reloaded: await keywords.FindAsync(id, Ct));
        });

        Assert.Equal(SaveKeywordResult.Stale, saved.result);
        Assert.Equal((0, Now.AddMinutes(1)), (saved.Reloaded!.GenerationAttempts, saved.Reloaded.NextAttemptAt));
    }

    [Fact]
    public async Task Removing_a_keyword_removes_its_terms()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var id = await AddAsync(app, "Inflação", Now);
        await UpdateAsync(app, id, keyword => Complete(keyword, "Inflação"));

        await app.WithDbAsync(db => new KeywordRepository(db).RemoveAsync(id, Ct));

        Assert.Equal(0, await CountTermsAsync(app));
    }

    [Theory]
    [InlineData("Related", 1.5)]
    [InlineData("Related", null)]
    [InlineData("Negative", 0.5)]
    public async Task The_database_refuses_a_weight_against_the_rules(string kind, double? weight)
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);
        var id = await AddAsync(app, "Inflação", Now);
        var value = (decimal?)weight;

        await Assert.ThrowsAsync<SqlException>(() => app.WithDbAsync(db => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO KeywordTerms (KeywordId, Term, ComparisonKey, Kind, Weight)
            VALUES ({id}, N'termo', N'termo', {kind}, {value})
            """,
            Ct)));
    }

    private static async Task<int> AddAsync(TestApplication app, string text, DateTimeOffset registeredAt)
    {
        var keyword = Keyword.Register(KeywordText.From(text), description: null, registeredAt);
        await app.WithDbAsync(db => new KeywordRepository(db).TryAddAsync(keyword, Ct));
        return keyword.Id;
    }

    private static Task<SaveKeywordResult> UpdateAsync(TestApplication app, int id, Action<Keyword> change) =>
        app.WithDbAsync(async db =>
        {
            var keywords = new KeywordRepository(db);
            var keyword = await keywords.FindAsync(id, Ct);
            change(keyword!);
            return await keywords.TrySaveAsync(keyword!, Ct);
        });

    private static Task<int> CountTermsAsync(TestApplication app) =>
        app.WithDbAsync(db => db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM KeywordTerms")
            .SingleAsync(Ct));

    private static void Complete(Keyword keyword, string text, string model = "fake/model")
    {
        keyword.TryBeginAttempt(Now);
        keyword.CompleteGeneration(Cloud(text), model, Now);
    }

    private static TermCloud Cloud(string keyword) =>
        TermCloud.TryCreate(
            KeywordText.From(keyword),
            [
                new("IPCA", TermKind.Synonym, 0.9m),
                new("Copom", TermKind.Related, 0.6m),
                new("inflação cósmica", TermKind.Negative, null),
            ],
            out var cloud)
            ? cloud
            : throw new InvalidOperationException("Invalid test cloud.");
}
