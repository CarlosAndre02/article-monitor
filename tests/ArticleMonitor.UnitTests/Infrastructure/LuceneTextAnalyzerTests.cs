using ArticleMonitor.Infrastructure.Text;

namespace ArticleMonitor.UnitTests.Infrastructure;

public sealed class LuceneTextAnalyzerTests : IDisposable
{
    private const string Portuguese = "pt-BR";

    private readonly LuceneTextAnalyzer _analyzer = new();

    [Theory]
    [InlineData("eleição", "eleições")]
    [InlineData("Inflação", "inflacao")]
    [InlineData("INFLAÇÕES", "inflação")]
    [InlineData("juros", "juro")]
    [InlineData("governos", "governo")]
    public void Inflections_case_and_accents_give_the_same_token(string word, string other) =>
        Assert.Equal(_analyzer.Analyze(word, Portuguese), _analyzer.Analyze(other, Portuguese));

    [Fact]
    public void A_token_never_matches_inside_another_word()
    {
        var tokens = _analyzer.Analyze("A média do setor subiu.", Portuguese);

        Assert.DoesNotContain(_analyzer.Analyze("IA", Portuguese).Single(), tokens);
    }

    [Fact]
    public void Stop_words_are_kept_so_multi_word_terms_stay_whole() =>
        Assert.Equal(3, _analyzer.Analyze("Banco do Brasil", Portuguese).Count);

    [Fact]
    public void Hyphens_split_words_and_numbers_stay_tokens() =>
        Assert.Equal(["covid", "19", "2026"], _analyzer.Analyze("Covid-19 2026", Portuguese));

    [Theory]
    [InlineData("")]
    [InlineData("   \n ")]
    [InlineData("— … !")]
    public void Text_without_words_gives_no_token(string text) =>
        Assert.Empty(_analyzer.Analyze(text, Portuguese));

    [Fact]
    public void A_language_without_a_stemmer_still_folds_case_and_accents()
    {
        Assert.Equal(["cafe", "elections"], _analyzer.Analyze("Café Elections", "en-US"));
        Assert.NotEqual(_analyzer.Analyze("elections", "en-US"), _analyzer.Analyze("election", "en-US"));
    }

    public void Dispose() => _analyzer.Dispose();
}
