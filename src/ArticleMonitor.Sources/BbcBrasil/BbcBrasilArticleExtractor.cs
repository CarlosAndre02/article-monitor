using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.Common.Html;

namespace ArticleMonitor.Sources.BbcBrasil;

/// <summary>Reads the text of a BBC News Brasil article page.</summary>
public sealed class BbcBrasilArticleExtractor : IArticleContentExtractor
{
    // CSS classes are generated and change between deploys; the attributes are stable. Body paragraphs carry
    // data-sticky-nav-anchor and intertitles are h2 with an id. Photo credits and captions (figure), byline, "most
    // read", app promotions and related links (section) never match.
    private const string TextBlockSelector = "main p[data-sticky-nav-anchor], main h2[id]";

    private const string BlockContainers = "section, figure, aside, header";

    // Long-form pieces end with the production team ("Créditos", then one paragraph per role).
    private const string CreditsHeading = "Créditos";

    public ExtractionResult Extract(string html, Uri pageUrl)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        if (string.IsNullOrWhiteSpace(html)) return ExtractionResult.Failed("Empty page.");

        var document = new HtmlParser().ParseDocument(html);
        var paragraphs = document.QuerySelectorAll(TextBlockSelector)
            .Where(block => block.Closest(BlockContainers) is null)
            .Select(block => HtmlText.CollapseWhitespace(block.TextContent))
            .TakeWhile(text => text != CreditsHeading);
        var text = HtmlText.JoinParagraphs(paragraphs);

        return text.Length == 0
            ? ExtractionResult.Failed("BBC article body not found.")
            : ExtractionResult.Succeeded(text, HtmlText.CanonicalUrl(document));
    }
}
