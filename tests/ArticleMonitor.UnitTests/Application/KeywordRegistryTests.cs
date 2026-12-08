using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Application;

public class KeywordRegistryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly InMemoryKeywordRepository _keywords = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failed_keyword_is_requested_again()
    {
        var keyword = Failed(Register());
        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(GenerationRequestResult.Requested, await CreateRegistry().RequestGenerationAsync(keyword.Id, Ct));

        Assert.Equal((KeywordStatus.Pending, Now.AddHours(1)), (keyword.Status, keyword.NextAttemptAt));
        Assert.Equal(1, _keywords.Saves);
    }

    [Fact]
    public async Task A_ready_keyword_is_not_generated_again()
    {
        var keyword = Register();
        keyword.TryBeginAttempt(Now);
        keyword.CompleteGeneration(Cloud(), "fake/model", Now);

        Assert.Equal(
            GenerationRequestResult.AlreadyReady, await CreateRegistry().RequestGenerationAsync(keyword.Id, Ct));
        Assert.Equal(0, _keywords.Saves);
    }

    [Fact]
    public async Task An_unknown_keyword_is_not_found() =>
        Assert.Equal(GenerationRequestResult.NotFound, await CreateRegistry().RequestGenerationAsync(42, Ct));

    [Fact]
    public async Task A_keyword_removed_while_requested_is_not_found()
    {
        var keyword = Failed(Register());
        _keywords.OnSave = removed =>
        {
            _keywords.RemoveAsync(removed.Id, Ct).GetAwaiter().GetResult();
            return SaveKeywordResult.Stale;
        };

        Assert.Equal(GenerationRequestResult.NotFound, await CreateRegistry().RequestGenerationAsync(keyword.Id, Ct));
    }

    [Fact]
    public async Task A_keyword_generated_while_requested_is_already_ready()
    {
        var keyword = Failed(Register());
        _keywords.OnSave = _ => SaveKeywordResult.Stale;

        Assert.Equal(
            GenerationRequestResult.AlreadyReady, await CreateRegistry().RequestGenerationAsync(keyword.Id, Ct));
    }

    private Keyword Register() =>
        _keywords.Add(Keyword.Register(KeywordText.From("Inflação"), description: null, Now));

    private static Keyword Failed(Keyword keyword)
    {
        while (keyword.Status == KeywordStatus.Pending)
        {
            keyword.TryBeginAttempt(Now);
            keyword.RecordFailedAttempt(GenerationFailure.Timeout, Now);
        }

        return keyword;
    }

    private static TermCloud Cloud() =>
        TermCloud.TryCreate(KeywordText.From("Inflação"), FakeTermCloudGenerator.ValidCandidates, out var cloud)
            ? cloud
            : throw new InvalidOperationException("Invalid test cloud.");

    private KeywordRegistry CreateRegistry() =>
        new(_keywords, _clock, new RecordingLogger<KeywordRegistry>());
}
