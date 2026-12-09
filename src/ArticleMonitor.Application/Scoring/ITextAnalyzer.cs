namespace ArticleMonitor.Application.Scoring;

/// <summary>
/// Turns text into the tokens the lexical score compares: a word gives the same token whatever its case, accents or
/// inflection ("Eleições" and "eleição"), and a token never matches inside another word ("IA" in "média").
/// </summary>
public interface ITextAnalyzer
{
    /// <param name="language">BCP 47 tag of the text, e.g. "pt-BR"; it picks the stemmer.</param>
    IReadOnlyList<string> Analyze(string text, string language);
}
