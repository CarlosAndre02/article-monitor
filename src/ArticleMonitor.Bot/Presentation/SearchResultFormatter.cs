using System.Text;
using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Search;
using Discord;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>
/// A page of <c>/buscar</c>: one embed per article, with the link, the excerpt, the relevance with its parts and
/// where each term appeared. The lengths below keep <see cref="ResultsPerMessage"/> embeds under Discord's 6,000
/// characters per message.
/// </summary>
internal static class SearchResultFormatter
{
    public const int ResultsPerMessage = 5;

    private const int TitleMaxLength = 256;
    private const int ExcerptMaxLength = 400;
    private const int ExplanationMaxLength = 300;
    private const int SourceMaxLength = 50;

    private const string FieldSeparator = " · ";

    // Less room than this would show a label with little more than an ellipsis.
    private const int MinTermsRoom = 10;

    private static readonly (string Label, Func<TermMatchResponse, int> Count)[] Fields =
    [
        ("título", match => match.Title),
        ("lead", match => match.Lead),
        ("corpo", match => match.Body),
    ];

    public static Reply Page(int keywordId, RelevantArticlePageResponse page)
    {
        var keyword = DiscordText.Safe(page.Keyword, KeywordLimits.TextMaxLength);
        var threshold = Percent.Of(page.MinRelevance);
        if (page.Items.Count == 0)
            return Reply.Of($"Nenhum artigo de **{keyword}** com relevância a partir de {threshold}.");

        var more = page.NextAfter is { } after
            ? new ComponentBuilder()
                .WithButton(
                    "Mais",
                    new SearchPageId(keywordId, Percent.FromShare(page.MinRelevance), after).ToCustomId(),
                    ButtonStyle.Secondary)
                .Build()
            : null;

        return new Reply(
            $"**{keyword}** · relevância a partir de {threshold}", [.. page.Items.Select(Article)], more);
    }

    /// <summary>
    /// Where each term appeared, e.g. "**título:** IPCA · **lead:** juros · **corpo:** IPCA \(3×\)", never longer
    /// than <paramref name="maxLength"/>: the labels in bold, the terms escaped and cut with an ellipsis.
    /// </summary>
    public static string Explain(IReadOnlyList<TermMatchResponse> matches, int maxLength)
    {
        var builder = new StringBuilder();
        foreach (var (label, terms) in TermsByField(matches))
        {
            var prefix = $"{(builder.Length > 0 ? FieldSeparator : string.Empty)}**{label}:** ";
            var room = maxLength - builder.Length - prefix.Length;
            if (room < MinTermsRoom) break;
            builder.Append(prefix).Append(DiscordText.Safe(terms, room));
        }

        return builder.ToString();
    }

    private static IEnumerable<(string Label, string Terms)> TermsByField(IReadOnlyList<TermMatchResponse> matches) =>
        Fields
            .Select(field => (field.Label, Terms: matches
                .Where(match => field.Count(match) > 0)
                .Select(match => field.Count(match) > 1 ? $"{match.Term} ({field.Count(match)}×)" : match.Term)
                .ToList()))
            .Where(field => field.Terms.Count > 0)
            .Select(field => (field.Label, string.Join(", ", field.Terms)));

    /// <summary>An article as every message shows it.</summary>
    public static Embed Article(RelevantArticleResponse article)
    {
        var embed = new EmbedBuilder()
            .WithTitle(DiscordText.Safe(article.Title, TitleMaxLength))
            .WithDescription(Description(article))
            // The footer is plain text: escaping its markdown would show the backslashes.
            .WithFooter(DiscordText.Plain(article.Source, SourceMaxLength))
            .WithTimestamp(article.PublishedAt ?? article.CollectedAt);

        // The URL was validated by the API; checked again because Discord refuses the whole message for a bad one.
        if (Uri.TryCreate(article.Url, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp))
            embed.WithUrl(url.AbsoluteUri);

        return embed.Build();
    }

    private static string Description(RelevantArticleResponse article)
    {
        var scores = $"**relevância {Percent.Of(article.Relevance)}** · lexical {Percent.Of(article.Lexical)} · "
            + $"semântica {Percent.Of(article.Semantic)}";
        var explanation = Explain(article.Matches, ExplanationMaxLength);

        return article.Excerpt is { } excerpt
            ? $"{DiscordText.Safe(excerpt, ExcerptMaxLength)}\n\n{scores}\n{explanation}"
            : $"{scores}\n{explanation}";
    }
}
