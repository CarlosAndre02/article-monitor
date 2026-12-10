using ArticleMonitor.Domain.Keywords;
using CsCheck;

namespace ArticleMonitor.UnitTests.Domain;

public class KeywordTextTests
{
    private const string ComposedInflacao = "Inflação";
    private const string DecomposedInflacao = "Inflac\u0327a\u0303o";

    // Accents both composed and combining, invisible characters (zero-width, bidi, NUL) and whitespace controls.
    private static readonly Gen<string> TypedText =
        Gen.String[Gen.Char["aAçÇãéÉ1. \n\t\u200B\u202E\u0000\u0301"], 0, 30];

    [Theory]
    [InlineData("  Taxa \n\t Selic  ", "Taxa Selic")]
    [InlineData("In\u200Bfla\u202Eção\u0000", ComposedInflacao)]
    [InlineData(DecomposedInflacao, ComposedInflacao)]
    public void Text_is_sanitized_and_composed(string raw, string expected) =>
        Assert.Equal(expected, Create(raw).Value);

    [Fact]
    public void Text_keeps_its_case_and_accents() =>
        Assert.Equal("IPCA e Inflação", Create("IPCA e Inflação").Value);

    [Theory]
    [InlineData(ComposedInflacao, "inflacao")]
    [InlineData(DecomposedInflacao, "INFLACAO")]
    [InlineData("IA", "ia")]
    [InlineData("  TAXA   selic ", "taxa Selic")]
    public void Case_and_accents_do_not_change_the_identity(string left, string right) =>
        Assert.Equal(Create(left).ComparisonKey, Create(right).ComparisonKey);

    [Fact]
    public void Comparison_key_has_no_accents_and_is_lower_case() =>
        Assert.Equal("inflacao e ipca", Create("Inflação e IPCA").ComparisonKey);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u200B\u202E")]
    [InlineData("...")]
    [InlineData("\u0301")]
    public void Text_without_a_letter_or_digit_is_rejected(string? raw) =>
        Assert.False(KeywordText.TryCreate(raw, out _));

    [Fact]
    public void Length_limit_applies_to_the_sanitized_text()
    {
        var atLimit = new string('a', KeywordText.MaxLength);

        Assert.True(KeywordText.TryCreate($"  {atLimit}\u200B  ", out _));
        Assert.False(KeywordText.TryCreate(atLimit + "a", out _));
    }

    [Fact]
    public void Sanitizing_twice_gives_the_same_keyword() =>
        TypedText.Sample(
            raw =>
            {
                if (!KeywordText.TryCreate(raw, out var text)) return;
                Assert.Equal(text, Create(text.Value));
            },
            iter: 2_000);

    [Theory]
    [InlineData(" IN\u200BFLA ", "infla")]
    [InlineData("Inflac\u0327", "inflac")]
    [InlineData("%_", "%_")]
    [InlineData(" \u200B ", "")]
    public void A_search_is_cleaned_and_folded_like_a_comparison_key(string raw, string expected) =>
        Assert.Equal(expected, KeywordText.FoldForSearch(raw));

    [Fact]
    public void The_start_of_a_keyword_searches_the_start_of_its_comparison_key() =>
        TypedText.Select(Gen.Int[0, 30]).Sample(
            (raw, length) =>
            {
                if (!KeywordText.TryCreate(raw, out var text)) return;
                var typed = text.Value[..Math.Min(length, text.Value.Length)];
                Assert.StartsWith(KeywordText.FoldForSearch(typed), text.ComparisonKey, StringComparison.Ordinal);
            },
            iter: 2_000);

    private static KeywordText Create(string raw) =>
        KeywordText.TryCreate(raw, out var text) ? text : throw new ArgumentException($"Rejected: '{raw}'");
}
