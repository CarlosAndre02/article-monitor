using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.UnitTests.Domain;

public class KeywordTermTests
{
    [Fact]
    public void A_term_is_sanitized_and_folded_for_comparison()
    {
        Assert.True(KeywordTerm.TryCreate(" Taxa\n Selic​ ", TermKind.Related, 0.6m, out var term));

        Assert.Equal(("Taxa Selic", "taxa selic"), (term.Term, term.ComparisonKey));
        Assert.Equal((TermKind.Related, 0.6m), (term.Kind, term.Weight));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_positive_weight_may_be_at_the_limits(int weight) =>
        Assert.True(KeywordTerm.TryCreate("juros", TermKind.Generic, weight, out _));

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    public void A_positive_weight_out_of_range_is_rejected(double weight) =>
        Assert.False(KeywordTerm.TryCreate("juros", TermKind.Synonym, (decimal)weight, out _));

    [Fact]
    public void A_positive_term_needs_a_weight() =>
        Assert.False(KeywordTerm.TryCreate("juros", TermKind.Related, weight: null, out _));

    [Fact]
    public void A_negative_term_has_no_weight()
    {
        Assert.True(KeywordTerm.TryCreate("inflação cósmica", TermKind.Negative, weight: null, out var term));
        Assert.Null(term.Weight);

        Assert.False(KeywordTerm.TryCreate("inflação cósmica", TermKind.Negative, 0m, out _));
    }

    [Fact]
    public void The_weight_keeps_two_decimals()
    {
        Assert.True(KeywordTerm.TryCreate("Copom", TermKind.Related, 0.666m, out var term));
        Assert.Equal(0.67m, term.Weight);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" - ")]
    public void A_term_without_letters_or_digits_is_rejected(string? raw) =>
        Assert.False(KeywordTerm.TryCreate(raw, TermKind.Related, 0.5m, out _));

    [Fact]
    public void A_term_over_the_limit_is_rejected()
    {
        Assert.True(KeywordTerm.TryCreate(new string('a', KeywordTerm.MaxLength), TermKind.Related, 0.5m, out _));
        Assert.False(
            KeywordTerm.TryCreate(new string('a', KeywordTerm.MaxLength + 1), TermKind.Related, 0.5m, out _));
    }

    [Fact]
    public void An_unknown_kind_is_rejected() =>
        Assert.False(KeywordTerm.TryCreate("juros", (TermKind)99, 0.5m, out _));
}
