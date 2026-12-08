namespace ArticleMonitor.Domain.Keywords;

/// <summary>How a term of the cloud relates to its keyword.</summary>
public enum TermKind
{
    /// <summary>Means the same as the keyword, e.g. "IPCA" for "inflação".</summary>
    Synonym,

    /// <summary>Usually appears with the keyword's topic, e.g. "Copom".</summary>
    Related,

    /// <summary>Broad, weak evidence on its own, e.g. "economia".</summary>
    Generic,

    /// <summary>Points to another meaning of the keyword: excludes the article instead of scoring it.</summary>
    Negative,
}
