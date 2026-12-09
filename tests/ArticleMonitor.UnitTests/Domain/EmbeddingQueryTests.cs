using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.UnitTests.Domain;

public class EmbeddingQueryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_keyword_is_embedded_from_its_description_and_strongest_terms() =>
        Assert.Equal(
            "Selic: Taxa básica de juros do Banco Central. taxa Selic, juros reais, Copom",
            EmbeddingQuery.For(Ready("Selic", "Taxa básica de juros do Banco Central")));

    [Fact]
    public void A_keyword_without_description_is_embedded_from_its_terms_alone() =>
        Assert.Equal("Selic. taxa Selic, juros reais, Copom", EmbeddingQuery.For(Ready("Selic", description: null)));

    [Fact]
    public void Only_the_strongest_positive_terms_go_in_and_negatives_never()
    {
        TermCandidate[] candidates =
        [
            .. Enumerable.Range(1, 10).Select(index => new TermCandidate($"t{index}", TermKind.Related, index / 10m)),
            new("fora", TermKind.Negative, null),
        ];

        var query = EmbeddingQuery.For(Ready("Tema", description: null, candidates));

        Assert.Equal("Tema. t10, t9, t8, t7, t6, t5, t4, t3", query);
    }

    [Fact]
    public void A_keyword_without_its_cloud_has_nothing_to_embed() =>
        Assert.Throws<InvalidOperationException>(
            () => EmbeddingQuery.For(Keyword.Register(KeywordText.From("Selic"), description: null, Now)));

    private static Keyword Ready(string text, string? description, TermCandidate[]? candidates = null)
    {
        var keyword = Keyword.Register(KeywordText.From(text), KeywordDescription.From(description), Now);
        Assert.True(keyword.TryBeginAttempt(Now));
        candidates ??=
        [
            new("juros reais", TermKind.Related, 0.6m),
            new("taxa Selic", TermKind.Synonym, 1m),
            new("Copom", TermKind.Related, 0.6m),
        ];
        Assert.True(TermCloud.TryCreate(keyword.ToText(), candidates, out var cloud));
        keyword.CompleteGeneration(cloud, "anthropic/claude-haiku-5-5", Now);
        return keyword;
    }
}
