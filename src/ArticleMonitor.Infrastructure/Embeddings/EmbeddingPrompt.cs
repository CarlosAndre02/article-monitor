using ArticleMonitor.Application.Embeddings;

namespace ArticleMonitor.Infrastructure.Embeddings;

/// <summary>
/// EmbeddingGemma's retrieval prompts (model card): the keyword is the query and the article the document. Without
/// them the similarities shift, and the calibrated marks in <c>Relevance</c> no longer apply.
/// </summary>
internal static class EmbeddingPrompt
{
    /// <summary>An article without lead is embedded from its title alone, which stands in as the text.</summary>
    public static string ForArticle(ArticleText article)
    {
        ArgumentNullException.ThrowIfNull(article);
        var text = string.IsNullOrWhiteSpace(article.Lead) ? article.Title : article.Lead;
        return $"title: {article.Title} | text: {text}";
    }

    public static string ForQuery(string query)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        return $"task: search result | query: {query}";
    }
}
