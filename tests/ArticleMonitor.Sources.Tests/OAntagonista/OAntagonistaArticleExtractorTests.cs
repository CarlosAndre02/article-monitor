using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.OAntagonista;
using ArticleMonitor.Sources.Tests.Contracts;

namespace ArticleMonitor.Sources.Tests.OAntagonista;

public class OAntagonistaArticleExtractorTests : ArticleContentExtractorContractTests
{
    protected override string ArticlePageHtml => SourceFixtures.Read("OAntagonista", "article.html");

    protected override Uri ArticlePageUrl { get; } =
        new("https://oantagonista.com.br/brasil/senado-ficticio-aprova-reforma/");

    [Fact]
    public void Reads_the_article_from_its_first_to_its_last_paragraph()
    {
        var text = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl).Text!;

        Assert.StartsWith("O Senado fictício aprovou", text, StringComparison.Ordinal);
        Assert.Contains("Próximos passos", text, StringComparison.Ordinal);
        Assert.EndsWith("otimista demais para o cenário atual.", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Leia mais")]
    [InlineData("Nunca foi tão fácil")]
    public void Leaves_out_links_to_other_articles_and_the_closing_call(string excerpt)
    {
        var text = CreateExtractor().Extract(ArticlePageHtml, ArticlePageUrl).Text!;

        Assert.DoesNotContain(excerpt, text, StringComparison.OrdinalIgnoreCase);
    }

    protected override IArticleContentExtractor CreateExtractor() => new OAntagonistaArticleExtractor();
}
