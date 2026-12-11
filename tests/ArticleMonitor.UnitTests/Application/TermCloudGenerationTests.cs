using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

public class TermCloudGenerationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly InMemoryKeywordRepository _keywords = new();
    private readonly FakeTermCloudGenerator _generator = new();
    private readonly RecordingLogger<TermCloudGeneration> _logger = new();
    private readonly RecordingOpsAlerts _alerts = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Generates_the_cloud_of_every_due_keyword()
    {
        var inflation = Register("Inflação");
        var selic = Register("Selic");

        var processed = await CreateUseCase().RunDueAsync(Ct);

        Assert.Equal(2, processed);
        Assert.All([inflation, selic], keyword => Assert.Equal(KeywordStatus.Ready, keyword.Status));
        Assert.Equal(["IPCA", "Copom"], inflation.Terms.Select(term => term.Term));
        Assert.Equal((FakeTermCloudGenerator.Model, Now), (inflation.CloudModel, inflation.CloudGeneratedAt));
    }

    [Fact]
    public async Task The_attempt_is_saved_before_the_LLM_is_called()
    {
        Register("Inflação");
        var saves = new List<(int Attempts, int Asked, KeywordStatus Status)>();
        _keywords.OnSave = keyword =>
        {
            saves.Add((keyword.GenerationAttempts, _generator.Asked.Count, keyword.Status));
            return SaveKeywordResult.Saved;
        };

        await CreateUseCase().RunDueAsync(Ct);

        Assert.Equal([(1, 0, KeywordStatus.Pending), (1, 1, KeywordStatus.Ready)], saves);
    }

    [Fact]
    public async Task Leaves_keywords_that_are_not_due_yet()
    {
        Register("Inflação", registeredAt: Now.AddMinutes(1));

        Assert.Equal(0, await CreateUseCase().RunDueAsync(Ct));
        Assert.Empty(_generator.Asked);
    }

    [Fact]
    public async Task An_invalid_answer_counts_as_a_failed_attempt()
    {
        var keyword = Register("Inflação");
        _generator.Answer("Inflação", [new("IPCA", TermKind.Synonym, 1.5m)]);

        await CreateUseCase().RunDueAsync(Ct);

        Assert.Equal(KeywordStatus.Pending, keyword.Status);
        Assert.Equal((1, GenerationFailure.InvalidResponse), (keyword.GenerationAttempts, keyword.FailureReason));
        Assert.Equal(Now.AddMinutes(2), keyword.NextAttemptAt);
        Assert.Empty(keyword.Terms);
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("InvalidResponse", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_provider_failure_schedules_the_next_attempt_and_moves_on()
    {
        var inflation = Register("Inflação");
        var selic = Register("Selic");
        _generator.Fail("Inflação", GenerationFailure.ProviderUnavailable);

        await CreateUseCase().RunDueAsync(Ct);

        Assert.Equal(GenerationFailure.ProviderUnavailable, inflation.FailureReason);
        Assert.Equal(Now.AddMinutes(2), inflation.NextAttemptAt);
        Assert.Equal(KeywordStatus.Ready, selic.Status);
        Assert.Empty(_alerts.Sent);
    }

    [Fact]
    public async Task An_unforeseen_error_counts_as_an_attempt()
    {
        var inflation = Register("Inflação");
        var selic = Register("Selic");
        _generator.Throw("Inflação", new NotSupportedException("Unknown option."));

        await CreateUseCase().RunDueAsync(Ct);

        Assert.Equal((1, GenerationFailure.Unexpected), (inflation.GenerationAttempts, inflation.FailureReason));
        Assert.Equal(Now.AddMinutes(2), inflation.NextAttemptAt);
        Assert.Equal(KeywordStatus.Ready, selic.Status);
    }

    [Fact]
    public async Task Shutting_down_leaves_the_attempt_without_a_reason()
    {
        var keyword = Register("Inflação");
        using var shutdown = new CancellationTokenSource();
        _generator.Throw("Inflação", new OperationCanceledException());
        await shutdown.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => CreateUseCase().RunDueAsync(shutdown.Token));

        Assert.Equal((1, Now.AddMinutes(2)), (keyword.GenerationAttempts, keyword.NextAttemptAt));
        Assert.Null(keyword.FailureReason);
    }

    [Fact]
    public async Task A_keyword_is_retried_when_due_and_never_after_the_last_attempt()
    {
        var keyword = Register("Inflação");
        _generator.Fail("Inflação", GenerationFailure.Timeout);
        var useCase = CreateUseCase();

        for (var run = 0; run < Keyword.MaxGenerationAttempts * 2; run++)
        {
            await useCase.RunDueAsync(Ct);
            _clock.Advance(TimeSpan.FromMinutes(30));
        }

        Assert.Equal(KeywordStatus.Failed, keyword.Status);
        Assert.Equal(Keyword.MaxGenerationAttempts, _generator.Asked.Count);
        Assert.Equal(
            new KeywordFailedAlert(keyword.Id, "Inflação", GenerationFailure.Timeout, Keyword.MaxGenerationAttempts),
            Assert.Single(_alerts.Sent));
    }

    [Fact]
    public async Task A_discarded_save_is_not_retried_in_the_same_run()
    {
        Register("Inflação");
        _generator.Fail("Inflação", GenerationFailure.Timeout);
        // As when a new request lands during the generation: the result's save loses, and the keyword is due again.
        _keywords.OnSave = keyword =>
        {
            if (_generator.Asked.Count == 0) return SaveKeywordResult.Saved;

            keyword.TryRequestGeneration(Now);
            return SaveKeywordResult.Stale;
        };

        Assert.Equal(1, await CreateUseCase().RunDueAsync(Ct));
        Assert.Single(_generator.Asked);
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("discarded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_keyword_removed_before_its_attempt_is_not_sent_to_the_LLM()
    {
        Register("Inflação");
        var selic = Register("Selic");
        _keywords.OnSave = keyword => keyword.Text == "Inflação" ? SaveKeywordResult.Stale : SaveKeywordResult.Saved;

        Assert.Equal(2, await CreateUseCase().RunDueAsync(Ct));
        Assert.Equal(["Selic"], _generator.Asked);
        Assert.Equal(KeywordStatus.Ready, selic.Status);
        Assert.Contains(_logger.Entries, entry => entry.Message.Contains("discarded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Attempts_that_never_recorded_an_outcome_fail_the_keyword_without_calling_the_LLM()
    {
        // As after five crashes mid-generation: every attempt began, none recorded its outcome.
        var keyword = Register("Inflação", registeredAt: Now.AddHours(-1));
        for (var attempt = 0; attempt < Keyword.MaxGenerationAttempts; attempt++)
            keyword.TryBeginAttempt(Now.AddHours(-1));
        Register("Selic");

        Assert.Equal(2, await CreateUseCase().RunDueAsync(Ct));

        Assert.Equal(["Selic"], _generator.Asked);
        Assert.Equal((KeywordStatus.Failed, GenerationFailure.Unexpected), (keyword.Status, keyword.FailureReason));
        Assert.Equal(keyword.Id, Assert.IsType<KeywordFailedAlert>(Assert.Single(_alerts.Sent)).KeywordId);
    }

    private Keyword Register(string text, DateTimeOffset? registeredAt = null) =>
        _keywords.Add(Keyword.Register(KeywordText.From(text), description: null, registeredAt ?? Now));

    private TermCloudGeneration CreateUseCase()
    {
        var services = new ServiceCollection()
            .AddSingleton<IKeywordRepository>(_keywords)
            .BuildServiceProvider();

        return new TermCloudGeneration(
            services.GetRequiredService<IServiceScopeFactory>(), _generator, _clock, _alerts, _logger);
    }
}
