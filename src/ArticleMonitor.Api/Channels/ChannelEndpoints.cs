using ArticleMonitor.Api.Keywords;
using ArticleMonitor.Api.Search;
using ArticleMonitor.Application.Channels;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Domain.Channels;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ArticleMonitor.Api.Channels;

/// <summary>
/// The channel of each keyword, and the deliveries its client sends there. Turns the requests into the use cases and
/// their results into HTTP; no rule lives here.
/// </summary>
internal static class ChannelEndpoints
{
    private const string ChannelIdRule = "Use the id of a Discord channel.";

    private static readonly string MinRelevanceRule =
        $"Use {KeywordChannel.MinRelevanceFloor} to {KeywordChannel.MinRelevanceCeiling}.";

    private static readonly string KindRule = $"Use {string.Join(" or ", Enum.GetNames<DeliveryKind>())}.";

    private static readonly string ReasonRule = $"Use {string.Join(" or ", Enum.GetNames<ChannelPauseReason>())}.";

    public static IEndpointRouteBuilder MapChannelEndpoints(this IEndpointRouteBuilder routes)
    {
        var channel = routes.MapGroup($"{KeywordEndpoints.Route}/{{id:int}}/channel")
            .WithTags("Channels")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        channel.MapPut("/", HandleLinkAsync)
            .WithSummary(
                "Links a keyword to the channel its relevant articles are sent to: first a digest of the most "
                + "relevant already collected, then each new one. Linking again resumes a paused channel.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        channel.MapDelete("/", HandleUnlinkAsync)
            .WithSummary("Stops sending a keyword's articles.");
        channel.MapPost("/deliveries", HandleAcknowledgeAsync)
            .WithSummary("Records a delivery as sent to the channel.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        channel.MapPost("/pause", HandlePauseAsync)
            .WithSummary("Stops sending to a channel that cannot be reached, until the keyword is linked again.")
            .ProducesProblem(StatusCodes.Status409Conflict);

        routes.MapGet("/channels/deliveries", HandleListDueAsync)
            .WithTags("Channels")
            .WithSummary("Lists what each channel is due, one delivery per channel; acknowledge each once sent.")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return routes;
    }

    private static async Task<Results<Ok<KeywordChannelResponse>, ValidationProblem, NotFound, ProblemHttpResult>>
        HandleLinkAsync(
            int id, LinkChannelRequest request, ChannelLinks links, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.ChannelId == 0) errors["channelId"] = [ChannelIdRule];
        if (request.MinRelevance is { } min && !KeywordChannel.IsValidMinRelevance(min))
            errors["minRelevance"] = [MinRelevanceRule];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        return await links.LinkAsync(id, request.ChannelId, request.MinRelevance, cancellationToken) switch
        {
            LinkResult.Linked linked => TypedResults.Ok(ToResponse(linked.Channel)),
            LinkResult.KeywordNotFound => TypedResults.NotFound(),
            _ => ChangedMeanwhile(),
        };
    }

    private static async Task<Results<NoContent, NotFound>> HandleUnlinkAsync(
        int id, ChannelLinks links, CancellationToken cancellationToken) =>
        await links.UnlinkAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static async Task<Ok<ChannelDeliveryResponse[]>> HandleListDueAsync(
        ChannelDelivery delivery, CancellationToken cancellationToken) =>
        TypedResults.Ok((await delivery.ListDueAsync(cancellationToken)).Select(ToResponse).ToArray());

    private static async Task<Results<NoContent, ValidationProblem, NotFound, ProblemHttpResult>>
        HandleAcknowledgeAsync(
            int id, AcknowledgeDeliveryRequest request, ChannelDelivery delivery, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.ChannelId == 0) errors["channelId"] = [ChannelIdRule];
        if (!TryParse(request.Kind, out DeliveryKind kind)) errors["kind"] = [KindRule];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var result = await delivery.AcknowledgeAsync(
            id, request.ChannelId, kind, request.ThroughArticleId, cancellationToken);
        return ToHttp(result);
    }

    private static async Task<Results<NoContent, ValidationProblem, NotFound, ProblemHttpResult>> HandlePauseAsync(
        int id, PauseChannelRequest request, ChannelDelivery delivery, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.ChannelId == 0) errors["channelId"] = [ChannelIdRule];
        if (!TryParse(request.Reason, out ChannelPauseReason reason)) errors["reason"] = [ReasonRule];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        return ToHttp(await delivery.PauseAsync(id, request.ChannelId, reason, cancellationToken));
    }

    // Names only: Enum.TryParse would also take a number, or a name in any case with ignoreCase.
    private static bool TryParse<TEnum>(string? name, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        return name is not null && Enum.GetNames<TEnum>().Contains(name) && Enum.TryParse(name, out value);
    }

    private static Results<NoContent, ValidationProblem, NotFound, ProblemHttpResult> ToHttp(
        ChannelUpdateResult result) => result switch
        {
            ChannelUpdateResult.Updated => TypedResults.NoContent(),
            ChannelUpdateResult.NotFound => TypedResults.NotFound(),
            _ => ChangedMeanwhile(),
        };

    private static ProblemHttpResult ChangedMeanwhile() =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Channel changed.",
            detail: "The keyword's channel changed since it was read, or the delivery is not due: read it again.");

    private static KeywordChannelResponse ToResponse(KeywordChannelSummary channel) =>
        new(
            channel.ChannelId,
            channel.MinRelevance,
            channel.LinkedAt,
            channel.PausedAt,
            channel.PauseReason?.ToString());

    private static ChannelDeliveryResponse ToResponse(PendingDelivery delivery) =>
        new(
            delivery.KeywordId,
            delivery.Keyword,
            delivery.ChannelId,
            delivery.MinRelevance,
            delivery.Kind.ToString(),
            [.. delivery.Items.Select(SearchEndpoints.ToResponse)],
            delivery.ThroughArticleId);

    /// <summary>The channel as the keyword endpoints show it.</summary>
    public static KeywordChannelResponse? ToResponseOrNull(KeywordChannelSummary? channel) =>
        channel is null ? null : ToResponse(channel);
}
