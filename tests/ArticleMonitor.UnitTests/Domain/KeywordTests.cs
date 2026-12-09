using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.UnitTests.Domain;

public class KeywordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_keyword_is_pending_until_its_term_cloud_exists()
    {
        KeywordText.TryCreate("Inflação", out var text);
        KeywordDescription.TryCreate("Preços ao consumidor no Brasil", out var description);

        var keyword = Keyword.Register(text!, description, Now);

        Assert.Equal(KeywordStatus.Pending, keyword.Status);
        Assert.Equal(("Inflação", "inflacao"), (keyword.Text, keyword.ComparisonKey));
        Assert.Equal("Preços ao consumidor no Brasil", keyword.Description);
        Assert.Equal(Now, keyword.RegisteredAt);
    }

    [Fact]
    public void A_new_keyword_is_due_right_away() =>
        Assert.Equal(Now, NewKeyword().NextAttemptAt);

    [Fact]
    public void Beginning_an_attempt_counts_it_and_schedules_the_next_in_case_its_outcome_is_lost()
    {
        var keyword = NewKeyword();

        Assert.True(keyword.TryBeginAttempt(Now));

        Assert.Equal((1, Now.AddMinutes(2)), (keyword.GenerationAttempts, keyword.NextAttemptAt));
        Assert.Equal(KeywordStatus.Pending, keyword.Status);
    }

    [Fact]
    public void Completing_the_generation_stores_the_cloud_and_its_origin()
    {
        var keyword = NewKeyword();
        Fail(keyword, GenerationFailure.Timeout);
        Begin(keyword);

        keyword.CompleteGeneration(Cloud(), "ollama/qwen3.5:4b", Now.AddMinutes(3));

        Assert.Equal(KeywordStatus.Ready, keyword.Status);
        Assert.Equal(["IPCA", "Copom"], keyword.Terms.Select(term => term.Term));
        Assert.Equal((2, "ollama/qwen3.5:4b", Now.AddMinutes(3)), (
            keyword.GenerationAttempts, keyword.CloudModel, keyword.CloudGeneratedAt));
        Assert.Null(keyword.NextAttemptAt);
        Assert.Null(keyword.FailureReason);
    }

    [Fact]
    public void Failed_attempts_wait_longer_each_time_and_thirty_minutes_in_all()
    {
        var keyword = NewKeyword();
        var failedAt = Now.AddMinutes(3);
        var waits = new List<TimeSpan>();

        for (var attempt = 1; attempt < Keyword.MaxGenerationAttempts; attempt++)
        {
            Begin(keyword);
            keyword.RecordFailedAttempt(GenerationFailure.ProviderUnavailable, failedAt);
            waits.Add(keyword.NextAttemptAt!.Value - failedAt);
        }

        Assert.Equal([2, 4, 8, 16], waits.Select(wait => wait.TotalMinutes));
        Assert.Equal(KeywordStatus.Pending, keyword.Status);
        Assert.Equal(GenerationFailure.ProviderUnavailable, keyword.FailureReason);
    }

    [Fact]
    public void The_last_failed_attempt_fails_the_keyword()
    {
        var keyword = FailedKeyword();

        Assert.Equal(KeywordStatus.Failed, keyword.Status);
        Assert.Equal(Keyword.MaxGenerationAttempts, keyword.GenerationAttempts);
        Assert.Equal(GenerationFailure.InvalidResponse, keyword.FailureReason);
        Assert.Null(keyword.NextAttemptAt);
    }

    [Fact]
    public void Attempts_whose_outcome_was_lost_still_run_out()
    {
        var keyword = NewKeyword();
        for (var attempt = 0; attempt < Keyword.MaxGenerationAttempts; attempt++) Begin(keyword);

        Assert.False(keyword.TryBeginAttempt(Now));

        Assert.Equal(KeywordStatus.Failed, keyword.Status);
        Assert.Equal(Keyword.MaxGenerationAttempts, keyword.GenerationAttempts);
        Assert.Equal(GenerationFailure.Unexpected, keyword.FailureReason);
        Assert.Null(keyword.NextAttemptAt);
    }

    [Fact]
    public void An_outcome_needs_an_attempt_begun()
    {
        var keyword = NewKeyword();

        Assert.Throws<InvalidOperationException>(() => keyword.CompleteGeneration(Cloud(), "model", Now));
        Assert.Throws<InvalidOperationException>(() => keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now));
    }

    [Fact]
    public void A_failed_keyword_can_be_requested_again_with_fresh_attempts()
    {
        var keyword = FailedKeyword();

        Assert.True(keyword.TryRequestGeneration(Now.AddHours(1)));

        Assert.Equal(KeywordStatus.Pending, keyword.Status);
        Assert.Equal((0, Now.AddHours(1)), (keyword.GenerationAttempts, keyword.NextAttemptAt));
        Assert.Null(keyword.FailureReason);
    }

    [Fact]
    public void A_pending_keyword_requested_again_is_due_right_away()
    {
        var keyword = NewKeyword();
        Fail(keyword, GenerationFailure.Timeout);

        Assert.True(keyword.TryRequestGeneration(Now.AddSeconds(5)));

        Assert.Equal((0, Now.AddSeconds(5)), (keyword.GenerationAttempts, keyword.NextAttemptAt));
    }

    [Fact]
    public void A_ready_keyword_keeps_its_cloud_when_requested_again()
    {
        var keyword = ReadyKeyword();

        Assert.False(keyword.TryRequestGeneration(Now));
        Assert.Equal(KeywordStatus.Ready, keyword.Status);
        Assert.Equal(2, keyword.Terms.Count);
    }

    [Fact]
    public void Only_a_pending_keyword_takes_part_in_a_generation()
    {
        var ready = ReadyKeyword();
        var failed = FailedKeyword();

        Assert.Throws<InvalidOperationException>(() => ready.TryBeginAttempt(Now));
        Assert.Throws<InvalidOperationException>(() => ready.CompleteGeneration(Cloud(), "model", Now));
        Assert.Throws<InvalidOperationException>(() => failed.TryBeginAttempt(Now));
        Assert.Throws<InvalidOperationException>(() => failed.RecordFailedAttempt(GenerationFailure.Timeout, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\u200B ")]
    public void A_blank_description_means_none(string? raw)
    {
        Assert.True(KeywordDescription.TryCreate(raw, out var description));
        Assert.Null(description);
    }

    [Fact]
    public void Description_is_sanitized() =>
        Assert.Equal(
            "Inteligência artificial, não o verbo",
            Description(" Inteligência\n artificial,\u202E não o verbo "));

    [Fact]
    public void Description_over_the_limit_is_rejected()
    {
        Assert.NotNull(Description(new string('a', KeywordDescription.MaxLength)));
        Assert.False(KeywordDescription.TryCreate(new string('a', KeywordDescription.MaxLength + 1), out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void A_cloud_needs_the_model_that_generated_it(string? model)
    {
        var keyword = NewKeyword();
        Begin(keyword);

        Assert.ThrowsAny<ArgumentException>(() => keyword.CompleteGeneration(Cloud(), model!, Now));
        Assert.Equal(KeywordStatus.Pending, keyword.Status);
    }

    [Fact]
    public void The_model_fits_its_column()
    {
        var keyword = NewKeyword();
        Begin(keyword);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => keyword.CompleteGeneration(Cloud(), new string('m', Keyword.ModelMaxLength + 1), Now));
        keyword.CompleteGeneration(Cloud(), new string('m', Keyword.ModelMaxLength), Now);
        Assert.Equal(KeywordStatus.Ready, keyword.Status);
    }

    [Fact]
    public void A_ready_keyword_starts_scoring_from_the_first_article_with_no_version_yet()
    {
        var keyword = ReadyKeyword();

        Assert.Equal((0L, 0), (keyword.ScoredThroughArticleId, keyword.ScoringVersion));
        Assert.Null(keyword.Embedding);
    }

    [Fact]
    public void A_ready_keyword_records_its_embedding_with_the_model()
    {
        var keyword = ReadyKeyword();
        var embedding = Embedding.From(Enumerable.Repeat(1f, Embedding.Dimensions).ToArray());

        keyword.CompleteEmbedding(embedding, "ollama/embeddinggemma@256");

        Assert.Equal((embedding, "ollama/embeddinggemma@256"), (keyword.Embedding, keyword.EmbeddingModel));
    }

    [Fact]
    public void A_keyword_without_its_cloud_is_never_embedded()
    {
        var embedding = Embedding.From(Enumerable.Repeat(1f, Embedding.Dimensions).ToArray());

        foreach (var keyword in new[] { NewKeyword(), FailedKeyword() })
        {
            Assert.Throws<InvalidOperationException>(
                () => keyword.CompleteEmbedding(embedding, "ollama/embeddinggemma@256"));
        }
    }

    [Fact]
    public void The_embedding_model_has_a_size_limit()
    {
        var keyword = ReadyKeyword();
        var embedding = Embedding.From(Enumerable.Repeat(1f, Embedding.Dimensions).ToArray());

        Assert.Throws<ArgumentOutOfRangeException>(
            () => keyword.CompleteEmbedding(embedding, new string('m', Keyword.ModelMaxLength + 1)));
        Assert.Throws<ArgumentException>(() => keyword.CompleteEmbedding(embedding, " "));
    }

    [Fact]
    public void The_scoring_cursor_only_moves_forward()
    {
        var keyword = ReadyKeyword();
        keyword.AdvanceScoring(42);
        keyword.AdvanceScoring(42);

        Assert.Throws<InvalidOperationException>(() => keyword.AdvanceScoring(41));
        Assert.Equal(42, keyword.ScoredThroughArticleId);
    }

    [Fact]
    public void Restarting_the_scoring_goes_back_to_the_first_article_with_the_new_version()
    {
        var keyword = ReadyKeyword();
        keyword.AdvanceScoring(42);

        keyword.RestartScoring(LexicalScorer.Version + 1);

        Assert.Equal((0L, LexicalScorer.Version + 1), (keyword.ScoredThroughArticleId, keyword.ScoringVersion));
    }

    [Fact]
    public void A_keyword_without_its_cloud_is_never_scored()
    {
        foreach (var keyword in new[] { NewKeyword(), FailedKeyword() })
        {
            Assert.Throws<InvalidOperationException>(() => keyword.AdvanceScoring(1));
            Assert.Throws<InvalidOperationException>(() => keyword.RestartScoring(LexicalScorer.Version));
        }
    }

    private static Keyword NewKeyword() => Keyword.Register(KeywordText.From("Inflação"), description: null, Now);

    private static Keyword ReadyKeyword()
    {
        var keyword = NewKeyword();
        Begin(keyword);
        keyword.CompleteGeneration(Cloud(), "ollama/qwen3.5:4b", Now);
        return keyword;
    }

    private static Keyword FailedKeyword()
    {
        var keyword = NewKeyword();
        for (var attempt = 0; attempt < Keyword.MaxGenerationAttempts; attempt++)
            Fail(keyword, GenerationFailure.InvalidResponse);

        return keyword;
    }

    private static void Fail(Keyword keyword, GenerationFailure reason)
    {
        Begin(keyword);
        keyword.RecordFailedAttempt(reason, Now);
    }

    private static void Begin(Keyword keyword) => Assert.True(keyword.TryBeginAttempt(Now));

    private static TermCloud Cloud() =>
        TermCloud.TryCreate(
            KeywordText.From("Inflação"),
            [new("IPCA", TermKind.Synonym, 0.9m), new("Copom", TermKind.Related, 0.6m)],
            out var cloud)
            ? cloud
            : throw new InvalidOperationException("Invalid test cloud.");

    private static string? Description(string raw) =>
        KeywordDescription.TryCreate(raw, out var description) ? description?.Value : throw new ArgumentException(raw);
}
