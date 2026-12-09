namespace ArticleMonitor.Domain.Scoring;

/// <summary>
/// How much an article is about a keyword: the lexical score combined with the semantic one. Each part is kept, so
/// the explanation shows both.
/// </summary>
public sealed class RelevanceScore
{
    internal RelevanceScore(decimal value, LexicalScore lexical, decimal semantic)
    {
        Value = value;
        Lexical = lexical;
        Semantic = semantic;
    }

    /// <summary>From 0 to 1, with two decimals.</summary>
    public decimal Value { get; }

    /// <summary>By the words the article uses, with what matched where.</summary>
    public LexicalScore Lexical { get; }

    /// <summary>The similarity of the embeddings, rescaled from 0 to 1, with two decimals.</summary>
    public decimal Semantic { get; }

    /// <summary>The lexical score decides what is stored: the semantic one only adjusts the matches.</summary>
    public bool IsStored => Lexical.IsStored;
}
