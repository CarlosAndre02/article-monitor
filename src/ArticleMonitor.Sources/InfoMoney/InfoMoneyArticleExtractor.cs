using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Sources.Common.Html;

namespace ArticleMonitor.Sources.InfoMoney;

/// <summary>Reads the text of an InfoMoney article page.</summary>
public sealed class InfoMoneyArticleExtractor : IArticleContentExtractor
{
    // CSS classes are utilities shared by the whole page; the body is the article marked with a data attribute.
    // Its text blocks are direct children: ads, newsletter and planner calls and "Leia também" come wrapped in divs.
    private const string Body = "article[data-ds-component='article']";

    private static readonly string TextBlockSelector = string.Join(
        ", ", new[] { "p", "h2", "h3", "blockquote", "ul > li", "ol > li" }.Select(block => $"{Body} > {block}"));

    public ExtractionResult Extract(string html, Uri pageUrl)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        if (string.IsNullOrWhiteSpace(html)) return ExtractionResult.Failed("Empty page.");

        var document = new HtmlParser().ParseDocument(html);
        var paragraphs = document.QuerySelectorAll(TextBlockSelector)
            .Where(block => !IsOnlyALink(block))
            .Select(block => block.TextContent);
        var text = HtmlText.JoinParagraphs(paragraphs);

        return text.Length == 0
            ? ExtractionResult.Failed("InfoMoney article body not found.")
            : ExtractionResult.Succeeded(text, HtmlText.CanonicalUrl(document));
    }

    // A block that is nothing but a link calls another article (e.g. a list item with its headline).
    private static bool IsOnlyALink(IElement block)
    {
        var links = string.Concat(block.QuerySelectorAll("a").Select(link => link.TextContent));
        var linkText = HtmlText.CollapseWhitespace(links);
        return linkText.Length > 0 && linkText == HtmlText.CollapseWhitespace(block.TextContent);
    }
}
