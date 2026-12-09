using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Application.Scoring;

public static class TextAnalyzerExtensions
{
    /// <summary>A missing lead or body, as in a lead-only article, is an empty field.</summary>
    public static ScoringText AnalyzeArticle(
        this ITextAnalyzer analyzer, string title, string? lead, string? body, string language)
    {
        ArgumentNullException.ThrowIfNull(analyzer);
        return new ScoringText(
            analyzer.Analyze(title, language),
            analyzer.Analyze(lead ?? string.Empty, language),
            analyzer.Analyze(body ?? string.Empty, language));
    }

    /// <summary>The keyword itself and the terms of its cloud, analyzed in the language of the article.</summary>
    public static IReadOnlyList<ScoringTerm> AnalyzeCloud(this ITextAnalyzer analyzer, Keyword keyword, string language)
    {
        ArgumentNullException.ThrowIfNull(analyzer);
        ArgumentNullException.ThrowIfNull(keyword);
        return
        [
            ScoringTerm.ForKeyword(keyword.Text, analyzer.Analyze(keyword.Text, language)),
            .. keyword.Terms.Select(term => ScoringTerm.For(term, analyzer.Analyze(term.Term, language))),
        ];
    }
}
