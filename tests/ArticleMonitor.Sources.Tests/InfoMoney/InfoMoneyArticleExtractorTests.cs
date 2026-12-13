using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.InfoMoney;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests.InfoMoney;

public class InfoMoneyArticleExtractorTests : ArticleContentExtractorContractTests
{
    private const string ExpectedText = """
        O índice de preços fictício subiu 0,2% em novembro, abaixo dos 0,4% de outubro.

        Economistas fictícios atribuem a desaceleração à queda dos alimentos.

        O que esperar

        Alimentos fictícios recuam 1,1%.

        Serviços fictícios sobem 0,5%.

        “O cenário fictício segue favorável”, disse um analista fictício.
        """;

    protected override string ArticlePageHtml => SourceFixtures.Read("InfoMoney", "article.html");

    protected override Uri ArticlePageUrl { get; } =
        new("https://www.infomoney.com.br/economia/inflacao-ficticia-desacelera/");

    [Fact]
    public void Reads_paragraphs_intertitles_lists_and_quotes_in_order()
    {
        var result = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl);

        Assert.Equal(ExpectedText, result.Text);
    }

    // Ads, newsletter and planner calls, links to other articles and the rest of the page are not the article.
    [Theory]
    [InlineData("Publicidade")]
    [InlineData("Newsletter")]
    [InlineData("Inscreva-se")]
    [InlineData("Leia também")]
    [InlineData("Outra matéria fictícia")]
    [InlineData("Juros fictícios: o que muda")]
    [InlineData("Planner InfoMoney")]
    [InlineData("Mais lidas")]
    [InlineData("Por Autor Fictício")]
    public void Leaves_out_ads_calls_and_links_to_other_articles(string excerpt)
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
        const string newLayout =
            "<html><body><article><p>Texto em um layout novo do InfoMoney.</p></article></body></html>";

        Assert.False(CreateExtractor().Extract(newLayout, ArticlePageUrl).IsSuccess);
    }

    protected override IArticleContentExtractor CreateExtractor() => new InfoMoneyArticleExtractor();
}
