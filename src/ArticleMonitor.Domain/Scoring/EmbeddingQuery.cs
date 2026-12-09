using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// The text a keyword is embedded from: the keyword, its description and its strongest terms. The keyword alone is
/// too short to place the topic, and the description is optional, so the cloud's terms always add context.
/// </summary>
public static class EmbeddingQuery
{
    /// <summary>Enough to name the topic; the weaker terms are generic and would blur it.</summary>
    public const int MaxTerms = 8;

    /// <summary>E.g. "Selic: Taxa básica de juros do Banco Central. taxa Selic, Copom, juros reais".</summary>
    public static string For(Keyword keyword)
    {
        ArgumentNullException.ThrowIfNull(keyword);
        if (keyword.Status != KeywordStatus.Ready)
            throw new InvalidOperationException($"Keyword {keyword.Id} has no term cloud to embed.");

        // A stable sort: terms of equal weight keep the cloud's order.
        var terms = keyword.Terms
            .Where(term => term.Kind != TermKind.Negative)
            .OrderByDescending(term => term.Weight)
            .Take(MaxTerms)
            .Select(term => term.Term);
        var description = keyword.Description is null ? string.Empty : $": {keyword.Description}";

        return $"{keyword.Text}{description}. {string.Join(", ", terms)}";
    }
}
