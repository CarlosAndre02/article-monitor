using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Infrastructure.Embeddings;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class EmbeddingPromptTests
{
    [Fact]
    public void An_article_is_a_document_with_its_title_and_lead() =>
        Assert.Equal(
            "title: IPCA sobe em novembro | text: Alta dos alimentos pressiona os preços",
            EmbeddingPrompt.ForArticle(
                new ArticleText("IPCA sobe em novembro", "Alta dos alimentos pressiona os preços")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_article_with_a_title_and_no_lead_uses_the_title_as_its_text(string? lead) =>
        Assert.Equal(
            "title: IPCA sobe em novembro | text: IPCA sobe em novembro",
            EmbeddingPrompt.ForArticle(new ArticleText("IPCA sobe em novembro", lead)));

    [Fact]
    public void A_keyword_is_a_retrieval_query() =>
        Assert.Equal(
            "task: search result | query: Selic. taxa Selic, Copom",
            EmbeddingPrompt.ForQuery("Selic. taxa Selic, Copom"));
}
