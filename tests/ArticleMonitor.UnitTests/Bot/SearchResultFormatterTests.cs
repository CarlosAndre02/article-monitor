using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Search;
using Discord;

namespace ArticleMonitor.UnitTests.Bot;

public class SearchResultFormatterTests
{
    // Discord's limits: all the embeds of a message, and an embed's title and description.
    private const int MaxEmbedsLength = 6000;
    private const int MaxTitleLength = 256;
    private const int MaxDescriptionLength = 4096;

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_explanation_says_where_each_term_appeared_with_the_fields_in_bold() =>
        Assert.Equal(
            "**título:** IPCA · **lead:** juros · **corpo:** IPCA \\(3×\\), Copom \\(2×\\)",
            SearchResultFormatter.Explain(
                [new("IPCA", 1, 0, 3), new("juros", 0, 1, 0), new("Copom", 0, 0, 2)], maxLength: 300));

    [Fact]
    public void The_terms_are_escaped_and_never_close_the_bold() =>
        Assert.Equal(
            "**título:** \\*\\*IPCA\\*\\*",
            SearchResultFormatter.Explain([new("**IPCA**", 1, 0, 0)], maxLength: 300));

    [Fact]
    public void A_long_explanation_is_cut_within_its_limit_and_leaves_out_the_fields_with_no_room()
    {
        var explanation = SearchResultFormatter.Explain(
            [new(new string('a', 40), 1, 0, 0), new("juros", 0, 0, 1)], maxLength: 30);

        Assert.Equal("**título:** " + new string('a', 17) + "…", explanation);
    }

    [Fact]
    public void A_result_shows_the_link_the_excerpt_and_the_relevance_with_its_parts()
    {
        var reply = SearchResultFormatter.Page(7, Page(Article("Selic **sobe**", "O Copom subiu a [Selic](x)")));
        var embed = Assert.Single(reply.Embeds);

        Assert.Equal("**Selic** · relevância a partir de 60%", reply.Text);
        Assert.Equal("Selic \\*\\*sobe\\*\\*", embed.Title);
        Assert.Equal("https://news.example/1", embed.Url);
        Assert.Equal(
            "O Copom subiu a \\[Selic\\]\\(x\\)\n\n**relevância 71%** · lexical 60% · semântica 82%\n"
            + "**título:** Selic · **corpo:** juros \\(3×\\)",
            embed.Description);
        Assert.Equal(("g1", Now), (embed.Footer?.Text, embed.Timestamp));
    }

    [Fact]
    public void The_footer_shows_the_source_without_escapes()
    {
        var article = Article("Selic") with { Source = "bbc-brasil" };

        var embed = Assert.Single(SearchResultFormatter.Page(7, Page(article)).Embeds);

        Assert.Equal("bbc-brasil", embed.Footer?.Text);
    }

    [Fact]
    public void Without_a_lead_the_result_shows_the_scores_only()
    {
        var embed = Assert.Single(SearchResultFormatter.Page(7, Page(Article("Selic", excerpt: null))).Embeds);

        Assert.StartsWith("**relevância 71%**", embed.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    public void A_link_that_is_not_http_is_left_out(string url)
    {
        var embed = Assert.Single(SearchResultFormatter.Page(7, Page(Article("Selic") with { Url = url })).Embeds);

        Assert.Null(embed.Url);
    }

    [Fact]
    public void A_page_with_more_results_has_a_button_for_the_next_one()
    {
        var reply = SearchResultFormatter.Page(7, Page(Article("Selic")) with { NextAfter = 40 });

        var button = Assert.IsType<ButtonComponent>(
            Assert.Single(Assert.IsType<ActionRowComponent>(Assert.Single(reply.Components!.Components)).Components));
        Assert.Equal(new SearchPageId(7, 60, 40).ToCustomId(), button.CustomId);
    }

    [Fact]
    public void The_last_page_has_no_button() =>
        Assert.Null(SearchResultFormatter.Page(7, Page(Article("Selic"))).Components);

    [Fact]
    public void No_result_says_so_with_the_threshold()
    {
        var reply = SearchResultFormatter.Page(7, new RelevantArticlePageResponse("Selic", [], null, 0.85m));

        Assert.Equal("Nenhum artigo de **Selic** com relevância a partir de 85%.", reply.Text);
        Assert.Empty(reply.Embeds);
    }

    [Fact]
    public void A_full_page_of_the_longest_results_fits_in_a_message()
    {
        // Every character escaped doubles the text; a cloud of 30 long terms found everywhere.
        var longest = Article(new string('*', 500), new string('_', 201)) with
        {
            Source = new string('#', 50),
            Matches = [.. Enumerable.Repeat(new TermMatchResponse(new string('[', 100), 9, 9, 9), 30)],
        };
        var page = Page([.. Enumerable.Repeat(longest, SearchResultFormatter.ResultsPerMessage)]);

        var embeds = SearchResultFormatter.Page(7, page).Embeds;

        Assert.All(embeds, embed =>
        {
            Assert.True(embed.Title.Length <= MaxTitleLength);
            Assert.True(embed.Description.Length <= MaxDescriptionLength);
        });
        Assert.True(embeds.Sum(embed => embed.Length) <= MaxEmbedsLength);
    }

    private static RelevantArticlePageResponse Page(params RelevantArticleResponse[] items) =>
        new("Selic", items, null, 0.60m);

    private static RelevantArticleResponse Article(string title, string? excerpt = "Lead.") =>
        new(
            1,
            "https://news.example/1",
            title,
            excerpt,
            "g1",
            Now,
            Now.AddHours(1),
            0.71m,
            0.60m,
            0.82m,
            [new("Selic", 1, 0, 0), new("juros", 0, 0, 3)]);
}
