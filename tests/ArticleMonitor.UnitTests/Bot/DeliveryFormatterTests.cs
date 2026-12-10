using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Search;

namespace ArticleMonitor.UnitTests.Bot;

public class DeliveryFormatterTests
{
    private const int MaxEmbedsLength = 6000;
    private const int MaxEmbedsPerMessage = 10;

    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_digest_says_it_holds_the_most_relevant_already_collected()
    {
        var message = Assert.Single(DeliveryFormatter.Messages(Delivery("Digest", 1)));

        Assert.Equal("**Selic\\_BR** · os mais relevantes já coletados, a partir de 70%", message.Text);
        Assert.Single(message.Embeds);
        Assert.Null(message.Components);
    }

    [Fact]
    public void New_articles_say_they_are_new() =>
        Assert.Equal(
            "**Selic\\_BR** · novos artigos a partir de 70%",
            Assert.Single(DeliveryFormatter.Messages(Delivery("New", 1))).Text);

    [Fact]
    public void The_articles_are_split_into_messages_only_the_first_saying_what_they_are()
    {
        var messages = DeliveryFormatter.Messages(Delivery("Digest", 10));

        Assert.Equal([5, 5], messages.Select(message => message.Embeds.Count));
        Assert.Equal([true, false], messages.Select(message => message.Text is not null));
        Assert.Equal(
            Enumerable.Range(1, 10).Select(id => $"Título {id}"),
            messages.SelectMany(message => message.Embeds).Select(embed => embed.Title));
    }

    [Fact]
    public void A_delivery_without_articles_sends_nothing() =>
        Assert.Empty(DeliveryFormatter.Messages(Delivery("Digest", 0)));

    [Fact]
    public void Every_message_of_the_longest_articles_fits_in_discord()
    {
        var longest = Article(1) with
        {
            Title = new string('*', 500),
            Excerpt = new string('_', 201),
            Source = new string('#', 50),
            Matches = [.. Enumerable.Repeat(new TermMatchResponse(new string('[', 100), 9, 9, 9), 30)],
        };
        var delivery = Delivery("Digest", 0) with { Items = [.. Enumerable.Repeat(longest, 10)] };

        Assert.All(DeliveryFormatter.Messages(delivery), message =>
        {
            Assert.True(message.Embeds.Count <= MaxEmbedsPerMessage);
            Assert.True(message.Embeds.Sum(embed => embed.Length) <= MaxEmbedsLength);
        });
    }

    private static ChannelDeliveryResponse Delivery(string kind, int count) =>
        new(7, "Selic_BR", 42, 0.70m, kind, [.. Enumerable.Range(1, count).Select(id => Article(id))], 120);

    private static RelevantArticleResponse Article(long id) =>
        new(id, $"https://news.example/{id}", $"Título {id}", "Lead.", "g1", Now, Now, 0.8m, 0.7m, 0.9m, []);
}
