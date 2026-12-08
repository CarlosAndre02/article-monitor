using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.UnitTests.Domain;

public class TermCloudTests
{
    private static readonly KeywordText Inflation = KeywordText.From("Inflação");

    [Fact]
    public void Keeps_the_terms_in_the_order_received()
    {
        Assert.True(TermCloud.TryCreate(
            Inflation,
            [Positive("IPCA", 0.9m), Positive("Copom", 0.6m), new("inflação cósmica", TermKind.Negative, null)],
            out var cloud));

        Assert.Equal(["IPCA", "Copom", "inflação cósmica"], cloud.Terms.Select(term => term.Term));
    }

    [Fact]
    public void Drops_repeated_terms_ignoring_case_and_accents()
    {
        TermCandidate[] repeated = [Positive("Preços", 0.8m), Positive("precos", 0.5m), Positive("PREÇOS", 0.1m)];

        Assert.True(TermCloud.TryCreate(Inflation, repeated, out var cloud));

        var term = Assert.Single(cloud.Terms);
        Assert.Equal(("Preços", 0.8m), (term.Term, term.Weight));
    }

    [Fact]
    public void Drops_the_keyword_itself()
    {
        Assert.True(TermCloud.TryCreate(Inflation, [Positive("inflacao", 1m), Positive("IPCA", 0.9m)], out var cloud));

        Assert.Equal(["IPCA"], cloud.Terms.Select(term => term.Term));
    }

    [Fact]
    public void An_invalid_candidate_rejects_the_cloud() =>
        Assert.False(TermCloud.TryCreate(Inflation, [Positive("IPCA", 0.9m), Positive("juros", 1.5m)], out _));

    [Fact]
    public void Needs_a_positive_term()
    {
        Assert.False(TermCloud.TryCreate(Inflation, [], out _));
        Assert.False(TermCloud.TryCreate(Inflation, [new("Big Bang", TermKind.Negative, null)], out _));
        Assert.False(TermCloud.TryCreate(Inflation, [Positive("Inflação", 1m)], out _));
    }

    [Fact]
    public void Past_the_limit_the_positives_with_the_highest_weights_fill_the_cloud()
    {
        var negatives = Negatives(2);
        var positives = Positives(TermCloud.MaxTerms);

        Assert.True(TermCloud.TryCreate(Inflation, [.. positives, .. negatives], out var cloud));

        Assert.Equal(TermCloud.MaxTerms, cloud.Terms.Count);
        Assert.Equal(negatives.Select(term => term.Term), Kept(cloud, TermKind.Negative));
        Assert.Equal(
            positives.OrderByDescending(term => term.Weight).Take(TermCloud.MaxTerms - 2).Select(term => term.Term),
            Kept(cloud, TermKind.Related));
    }

    [Fact]
    public void Keeps_the_first_negatives_up_to_their_limit()
    {
        var negatives = Negatives(TermCloud.MaxNegatives + 2);

        Assert.True(TermCloud.TryCreate(Inflation, [Positive("IPCA", 0.9m), .. negatives], out var cloud));

        Assert.Equal(
            negatives.Take(TermCloud.MaxNegatives).Select(term => term.Term), Kept(cloud, TermKind.Negative));
    }

    private static TermCandidate Positive(string term, decimal weight) => new(term, TermKind.Related, weight);

    // Weights from 0.01 up, so each term has its own rank.
    private static List<TermCandidate> Positives(int count) =>
        [.. Enumerable.Range(1, count).Select(index => Positive($"termo {index}", index / 100m))];

    private static List<TermCandidate> Negatives(int count) =>
        [.. Enumerable.Range(1, count).Select(index => Negative($"negativo {index}"))];

    private static TermCandidate Negative(string term) => new(term, TermKind.Negative, Weight: null);

    private static IEnumerable<string?> Kept(TermCloud cloud, TermKind kind) =>
        cloud.Terms.Where(term => term.Kind == kind).Select(term => (string?)term.Term);
}
