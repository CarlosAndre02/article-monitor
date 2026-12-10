using ArticleMonitor.Application.Search;
using CsCheck;

namespace ArticleMonitor.UnitTests.Application;

public class ArticleExcerptTests
{
    // Whole characters only: an emoji is two chars, and a lone half of one is not text.
    private static readonly string[] Pieces = ["a", "b", " ", ",", ";", "😀"];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_lead_has_no_excerpt(string? lead) => Assert.Null(ArticleExcerpt.From(lead));

    [Fact]
    public void A_short_lead_is_the_excerpt() =>
        Assert.Equal("O Copom manteve a Selic.", ArticleExcerpt.From(" O Copom manteve a Selic. "));

    [Fact]
    public void A_lead_at_the_limit_is_kept_whole()
    {
        var lead = new string('a', ArticleExcerpt.MaxLength);

        Assert.Equal(lead, ArticleExcerpt.From(lead));
    }

    [Fact]
    public void A_long_lead_is_cut_at_the_last_space_with_an_ellipsis()
    {
        var lead = string.Concat(Enumerable.Repeat("juros, ", 40));

        var excerpt = ArticleExcerpt.From(lead)!;

        Assert.EndsWith("juros…", excerpt, StringComparison.Ordinal);
        Assert.True(excerpt.Length <= ArticleExcerpt.MaxLength + 1);
    }

    [Fact]
    public void A_long_lead_without_spaces_is_cut_at_the_limit()
    {
        var excerpt = ArticleExcerpt.From(new string('a', ArticleExcerpt.MaxLength + 50))!;

        Assert.Equal(new string('a', ArticleExcerpt.MaxLength) + "…", excerpt);
    }

    [Fact]
    public void A_cut_never_splits_a_character_in_two()
    {
        var lead = new string('a', ArticleExcerpt.MaxLength - 1) + "😀😀";

        var excerpt = ArticleExcerpt.From(lead)!;

        Assert.Equal(new string('a', ArticleExcerpt.MaxLength - 1) + "…", excerpt);
    }

    [Fact]
    public void An_excerpt_is_the_start_of_the_lead_and_never_longer_than_the_limit() =>
        Gen.Int[0, Pieces.Length - 1].Select(index => Pieces[index]).Array[0, 300].Select(string.Concat).Sample(
            lead =>
            {
                var excerpt = ArticleExcerpt.From(lead);
                if (excerpt is null) return;

                var text = excerpt.TrimEnd('…');
                Assert.StartsWith(text, lead.Trim(), StringComparison.Ordinal);
                Assert.True(excerpt.Length <= ArticleExcerpt.MaxLength + 1);
                Assert.False(text.Length > 0 && char.IsHighSurrogate(text[^1]));
            },
            iter: 2_000);
}
