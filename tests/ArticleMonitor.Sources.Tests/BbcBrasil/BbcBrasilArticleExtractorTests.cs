using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.BbcBrasil;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests.BbcBrasil;

public class BbcBrasilArticleExtractorTests : ArticleContentExtractorContractTests
{
    private const string ExpectedText = """
        O aluguel fictício subiu 12% em um ano, segundo um índice inventado para esta fixture.

        Por que os preços sobem

        Especialistas fictícios citam a falta de oferta e os juros altos.
        """;

    protected override string ArticlePageHtml => SourceFixtures.Read("BbcBrasil", "article.html");

    protected override Uri ArticlePageUrl { get; } = new("https://www.bbc.com/portuguese/articles/cficticia01");

    [Fact]
    public void Reads_paragraphs_and_intertitles_in_order()
    {
        var result = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl);

        Assert.Equal(ExpectedText, result.Text);
    }

    // Byline, photo credits and captions, side boxes and the production team are not the article.
    [Theory]
    [InlineData("Autor Fictício")]
    [InlineData("Tempo de leitura")]
    [InlineData("Crédito")]
    [InlineData("Legenda da foto")]
    [InlineData("Mais lidas")]
    [InlineData("Outra reportagem fictícia")]
    [InlineData("Produção e edição")]
    [InlineData("Menu da BBC")]
    public void Leaves_out_byline_captions_side_boxes_and_credits(string excerpt)
    {
        var text = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl).Text!;

        Assert.DoesNotContain(excerpt, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reads_the_canonical_url()
    {
        var result = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl);

        Assert.Equal(ArticlePageUrl.ToString(), result.CanonicalUrl);
    }

    [Fact]
    public void Fails_when_the_layout_changes_so_the_core_tries_the_generic_extractor()
    {
        const string newLayout = "<html><body><main><p>Texto em um layout novo da BBC.</p></main></body></html>";

        Assert.False(CreateExtractor().Extract(newLayout, ArticlePageUrl).IsSuccess);
    }

    protected override IArticleContentExtractor CreateExtractor() => new BbcBrasilArticleExtractor();
}
