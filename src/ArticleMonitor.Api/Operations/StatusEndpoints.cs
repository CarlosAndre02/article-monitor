using ArticleMonitor.Application.Operations;
using ArticleMonitor.Contracts.Operations;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ArticleMonitor.Api.Operations;

/// <summary>How the collection and the pipeline after it are doing, for the bot's /status.</summary>
internal static class StatusEndpoints
{
    public const string Route = "/status";

    public static IEndpointRouteBuilder MapStatusEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet(Route, HandleStatusAsync)
            .WithTags("Operations")
            .WithSummary(
                "The latest run of each source, the keywords by status and the articles waiting for the embedding.")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return routes;
    }

    private static async Task<Ok<StatusResponse>> HandleStatusAsync(
        IOperationsQueries queries, CancellationToken cancellationToken) =>
        TypedResults.Ok(ToResponse(await queries.GetStatusAsync(cancellationToken)));

    private static StatusResponse ToResponse(OperationsStatus status) =>
        new(
            [.. status.Sources.Select(source => new SourceStatusResponse(
                source.Source, source.IsEnabled, source.LastRun is { } run ? ToResponse(run) : null))],
            new KeywordCountsResponse(status.Keywords.Ready, status.Keywords.Pending, status.Keywords.Failed),
            status.ArticlesAwaitingEmbedding);

    private static RunSummaryResponse ToResponse(RunSummary run) =>
        new(
            run.Id,
            run.Status.ToString(),
            run.StartedAt,
            run.FinishedAt,
            run.Added,
            run.Failures,
            run.PossibleGap,
            run.DegradedContent);
}
