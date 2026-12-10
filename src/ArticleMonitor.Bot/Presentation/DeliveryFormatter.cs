using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;

namespace ArticleMonitor.Bot.Presentation;

/// <summary>
/// What a channel receives: the articles of a delivery as in <c>/buscar</c>, split into messages Discord accepts, the
/// first one saying what they are.
/// </summary>
internal static class DeliveryFormatter
{
    public const string Digest = "Digest";

    /// <summary>The messages to send, in order; none when the delivery has no article.</summary>
    public static IReadOnlyList<Reply> Messages(ChannelDeliveryResponse delivery)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        return
        [
            .. delivery.Items
                .Select(SearchResultFormatter.Article)
                .Chunk(SearchResultFormatter.ResultsPerMessage)
                .Select((embeds, index) => new Reply(index == 0 ? Header(delivery) : null, embeds, null)),
        ];
    }

    private static string Header(ChannelDeliveryResponse delivery)
    {
        var keyword = DiscordText.Safe(delivery.Keyword, KeywordLimits.TextMaxLength);
        var threshold = Percent.Of(delivery.MinRelevance);

        return delivery.Kind == Digest
            ? $"**{keyword}** · os mais relevantes já coletados, a partir de {threshold}"
            : $"**{keyword}** · novos artigos a partir de {threshold}";
    }
}
