using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.UnitTests.Application;

/// <summary>Keywords in memory. Ids are assigned on add, as the database's identity column does.</summary>
internal sealed class InMemoryKeywordRepository : IKeywordRepository
{
    private readonly List<Keyword> _keywords = [];

    /// <summary>Decides each save; by default every save succeeds.</summary>
    public Func<Keyword, SaveKeywordResult> OnSave { get; set; } = _ => SaveKeywordResult.Saved;

    public int Saves { get; private set; }

    public Keyword Add(Keyword keyword)
    {
        typeof(Keyword).GetProperty(nameof(Keyword.Id))!.SetValue(keyword, _keywords.Count + 1);
        _keywords.Add(keyword);
        return keyword;
    }

    public Task<AddKeywordResult> TryAddAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        Add(keyword);
        return Task.FromResult(AddKeywordResult.Added);
    }

    public Task<bool> RemoveAsync(int id, CancellationToken cancellationToken) =>
        Task.FromResult(_keywords.RemoveAll(keyword => keyword.Id == id) > 0);

    public Task<Keyword?> FindAsync(int id, CancellationToken cancellationToken) =>
        Task.FromResult(_keywords.SingleOrDefault(keyword => keyword.Id == id));

    public Task<Keyword?> FindNextDueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.FromResult(_keywords
            .Where(keyword => keyword.Status == KeywordStatus.Pending && keyword.NextAttemptAt <= now)
            .OrderBy(keyword => keyword.NextAttemptAt)
            .ThenBy(keyword => keyword.Id)
            .FirstOrDefault());

    public Task<SaveKeywordResult> TrySaveAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        Saves++;
        return Task.FromResult(OnSave(keyword));
    }
}

/// <summary>Answers each keyword with what was set for it, or with a fixed cloud.</summary>
internal sealed class FakeTermCloudGenerator : ITermCloudGenerator
{
    public const string Model = "fake/model";

    private readonly Dictionary<string, Func<GeneratedTerms>> _answers = [];

    public List<string> Asked { get; } = [];

    public static IReadOnlyList<TermCandidate> ValidCandidates { get; } =
        [new("IPCA", TermKind.Synonym, 0.9m), new("Copom", TermKind.Related, 0.6m)];

    public void Answer(string keyword, IReadOnlyList<TermCandidate> candidates) =>
        _answers[keyword] = () => new GeneratedTerms(candidates, Model);

    public void Fail(string keyword, GenerationFailure reason) =>
        Throw(keyword, new TermCloudGenerationException(reason, "Fake failure."));

    public void Throw(string keyword, Exception exception) => _answers[keyword] = () => throw exception;

    public Task<GeneratedTerms> GenerateAsync(
        KeywordText keyword, KeywordDescription? description, CancellationToken cancellationToken)
    {
        Asked.Add(keyword.Value);
        return Task.FromResult(_answers.TryGetValue(keyword.Value, out var answer)
            ? answer()
            : new GeneratedTerms(ValidCandidates, Model));
    }
}
