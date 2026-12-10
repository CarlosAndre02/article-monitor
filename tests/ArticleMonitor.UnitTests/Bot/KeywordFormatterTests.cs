using ArticleMonitor.Bot.Commands;
using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Keywords;
using Discord;

namespace ArticleMonitor.UnitTests.Bot;

public class KeywordFormatterTests
{
    private const int MaxDescriptionLength = 4096;

    private static readonly DateTimeOffset GeneratedAt = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_list_shows_each_keyword_with_its_id_and_status()
    {
        var reply = KeywordFormatter.List(new([Keyword(3, "Selic", "Ready"), Keyword(4, "IA_*", "Pending")], null));

        Assert.Equal(
            "`3` **Selic** · pronta\n`4` **IA\\_\\*** · pendente",
            Assert.Single(reply.Embeds).Description);
        Assert.Null(reply.Components);
    }

    [Fact]
    public void The_list_shows_where_each_keyword_is_sent()
    {
        var reply = KeywordFormatter.List(new(
            [
                Keyword(3, "Selic", "Ready") with { Channel = new(42, 0.7m, GeneratedAt, null, null) },
                Keyword(4, "IPCA", "Ready") with { Channel = new(43, 0.8m, GeneratedAt, GeneratedAt, "NoPermission") },
            ],
            null));

        Assert.Equal(
            "`3` **Selic** · pronta · <#42> a partir de 70%\n"
            + "`4` **IPCA** · pronta · <#43> pausado: sem permissão no canal",
            Assert.Single(reply.Embeds).Description);
    }

    [Fact]
    public void A_full_list_of_the_longest_keywords_fits_in_an_embed()
    {
        var longest = Keyword(int.MaxValue, new string('*', 100), "Pending") with
        {
            Channel = new(ulong.MaxValue, 1m, GeneratedAt, GeneratedAt, "ChannelNotFound"),
        };
        var page = new KeywordPageResponse([.. Enumerable.Repeat(longest, KeywordFormatter.KeywordsPerMessage)], 1);

        Assert.True(Assert.Single(KeywordFormatter.List(page).Embeds).Description.Length <= MaxDescriptionLength);
    }

    [Fact]
    public void A_list_with_more_keywords_has_a_button_for_the_next_page()
    {
        var reply = KeywordFormatter.List(new([Keyword(3, "Selic", "Ready")], 3));

        Assert.Equal(CustomIds.For(CustomIds.KeywordsMore, 3), Button(reply).CustomId);
    }

    [Fact]
    public void An_empty_list_says_how_to_register() =>
        Assert.Equal(
            "Nenhuma palavra cadastrada. Use `/palavra add`.",
            KeywordFormatter.List(new([], null)).Text);

    [Fact]
    public void A_ready_cloud_shows_its_terms_by_kind_with_their_weights()
    {
        var reply = KeywordFormatter.Cloud(Details("Ready") with
        {
            Terms =
            [
                new("taxa Selic", "Synonym", 0.9m), new("Copom", "Related", 0.6m), new("juros", "Related", 0.55m),
                new("selic do bar", "Negative", null),
            ],
        });

        Assert.Equal(
            "_Taxa básica de juros_\n"
            + $"**pronta** · gerada por anthropic/claude\\-haiku\\-5\\-5 em <t:{GeneratedAt.ToUnixTimeSeconds()}:f>\n"
            + "**Sinônimos:** taxa Selic (0,90)\n"
            + "**Relacionados:** Copom (0,60), juros (0,55)\n"
            + "**Negativos:** selic do bar",
            Assert.Single(reply.Embeds).Description);
        Assert.Null(reply.Components);
    }

    [Fact]
    public void A_failed_cloud_says_why_and_offers_to_generate_it_again()
    {
        var reply = KeywordFormatter.Cloud(Details("Failed") with
        {
            Description = null, GenerationAttempts = 5, FailureReason = "ProviderUnavailable",
        });

        Assert.Equal(
            "**falhou** após 5 tentativas: o provedor do modelo estava indisponível",
            Assert.Single(reply.Embeds).Description);
        Assert.Equal(CustomIds.For(CustomIds.KeywordGenerate, 3), Button(reply).CustomId);
    }

    [Fact]
    public void A_pending_cloud_can_be_generated_now() =>
        Assert.Equal(
            CustomIds.For(CustomIds.KeywordGenerate, 3),
            Button(KeywordFormatter.Cloud(Details("Pending") with { GenerationAttempts = 1 })).CustomId);

    [Fact]
    public void The_largest_cloud_fits_in_an_embed()
    {
        var reply = KeywordFormatter.Cloud(Details("Ready") with
        {
            Description = new string('*', KeywordLimits.DescriptionMaxLength),
            Terms = [.. Enumerable.Repeat(new KeywordTermResponse(new string('[', 100), "Related", 1m), 30)],
            CloudModel = new string('_', 100),
        });

        Assert.True(Assert.Single(reply.Embeds).Description.Length <= MaxDescriptionLength);
    }

    [Theory]
    [InlineData("Ready", "Selic")]
    [InlineData("Pending", "Selic (pendente)")]
    public void An_autocomplete_choice_shows_a_keyword_not_ready(string status, string expected) =>
        Assert.Equal(expected, KeywordFormatter.Choice(Keyword(3, "Selic", status)));

    [Fact]
    public void An_autocomplete_choice_fits_in_100_characters() =>
        Assert.Equal(100, KeywordFormatter.Choice(Keyword(3, new string('a', 100), "Failed")).Length);

    private static ButtonComponent Button(Reply reply) =>
        Assert.IsType<ButtonComponent>(
            Assert.IsType<ActionRowComponent>(Assert.Single(reply.Components!.Components)).Components.First());

    private static KeywordResponse Keyword(int id, string text, string status) =>
        new(id, text, null, status, GeneratedAt);

    private static KeywordDetailsResponse Details(string status) =>
        new(3, "Selic", "Taxa básica de juros", status, GeneratedAt, [], 1, null, "anthropic/claude-haiku-5-5",
            GeneratedAt);
}
