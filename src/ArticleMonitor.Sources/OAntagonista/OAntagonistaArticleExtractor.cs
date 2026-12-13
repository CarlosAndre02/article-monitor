using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.Common.Extraction;
using ArticleMonitor.Sources.Common.Html;

namespace ArticleMonitor.Sources.OAntagonista;

/// <summary>
/// Reads an O Antagonista article with the generic extractor, which gets the body right, and takes out the
/// paragraphs that are not the article: links to other pieces and the site's closing call.
/// </summary>
public sealed class OAntagonistaArticleExtractor : IArticleContentExtractor
{
    private static readonly string[] BoilerplatePrefixes =
    [
        "Leia mais:",
        "Leia também:",
        "Nunca foi tão fácil ficar bem informado",
    ];

    private readonly ReadabilityExtractor _readability = new();

    public ExtractionResult Extract(string html, Uri pageUrl)
    {
        var result = _readability.Extract(html, pageUrl);
        if (!result.IsSuccess) return result;

        var text = HtmlText.JoinParagraphs(
            result.Text!.Split(HtmlText.ParagraphSeparator).Where(paragraph => !IsBoilerplate(paragraph)));

        return text.Length == 0
            ? ExtractionResult.Failed("O Antagonista article has only boilerplate.")
            : ExtractionResult.Succeeded(text, result.CanonicalUrl);
    }

    private static bool IsBoilerplate(string paragraph) =>
        BoilerplatePrefixes.Any(prefix => paragraph.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}
