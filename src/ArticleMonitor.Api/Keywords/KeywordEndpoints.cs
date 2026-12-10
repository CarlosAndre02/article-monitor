using ArticleMonitor.Api.Channels;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ArticleMonitor.Api.Keywords;

/// <summary>Turns the requests into domain values and the use-case results into HTTP. No rule lives here.</summary>
internal static class KeywordEndpoints
{
    public const string Route = "/keywords";
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    private static readonly string TextRule =
        $"Use up to {KeywordText.MaxLength} characters, with at least one letter or digit.";

    private static readonly string DescriptionRule = $"Use up to {KeywordDescription.MaxLength} characters.";

    private static readonly string PageSizeRule = $"Use 1 to {MaxPageSize}.";

    private static readonly string SearchRule = $"Use up to {KeywordText.MaxLength} characters.";

    public static IEndpointRouteBuilder MapKeywordEndpoints(this IEndpointRouteBuilder routes)
    {
        // TypedResults describe each response in the OpenAPI specification; the ones below come from elsewhere.
        var keywords = routes.MapGroup(Route)
            .WithTags("Keywords")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        keywords.MapPost("/", HandleRegisterAsync)
            .WithSummary("Registers a keyword, pending until its term cloud is generated.")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
        keywords.MapGet("/", HandleListAsync)
            .WithSummary(
                "Lists the keywords in registration order, one page at a time; with search, only the ones starting "
                + "with it, ignoring case and accents.");
        keywords.MapGet("/{id:int}", HandleFindAsync)
            .WithSummary("Finds a keyword, with its term cloud.");
        keywords.MapPost("/{id:int}/generation", HandleRequestGenerationAsync)
            .WithSummary("Generates a pending or failed keyword's term cloud right away, with a fresh set of attempts.")
            .ProducesProblem(StatusCodes.Status409Conflict);
        keywords.MapDelete("/{id:int}", HandleRemoveAsync)
            .WithSummary("Removes a keyword and everything generated from it.");

        return routes;
    }

    private static async Task<Results<Created<KeywordResponse>, ValidationProblem, ProblemHttpResult>>
        HandleRegisterAsync(
            RegisterKeywordRequest request, KeywordRegistry registry, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (!KeywordText.TryCreate(request.Text, out var text)) errors["text"] = [TextRule];
        if (!KeywordDescription.TryCreate(request.Description, out var description))
            errors["description"] = [DescriptionRule];

        if (text is null || errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var keyword = await registry.RegisterAsync(text, description, cancellationToken);
        if (keyword is null)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Keyword already registered.",
                detail: $"'{text.Value}' matches a registered keyword, ignoring case and accents.");
        }

        return TypedResults.Created($"{Route}/{keyword.Id}", ToResponse(keyword));
    }

    private static async Task<Results<Ok<KeywordPageResponse>, ValidationProblem>> HandleListAsync(
        int? after, int? limit, string? search, IKeywordQueries queries, CancellationToken cancellationToken)
    {
        var pageSize = limit ?? DefaultPageSize;
        var keyPrefix = search is null ? null : KeywordText.FoldForSearch(search);

        var errors = new Dictionary<string, string[]>();
        if (pageSize is < 1 or > MaxPageSize) errors["limit"] = [PageSizeRule];
        if (keyPrefix?.Length > KeywordText.MaxLength) errors["search"] = [SearchRule];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        var page = await queries.ListAsync(after, pageSize, keyPrefix, cancellationToken);
        return TypedResults.Ok(new KeywordPageResponse([.. page.Items.Select(ToResponse)], page.NextAfterId));
    }

    private static async Task<Results<Ok<KeywordDetailsResponse>, NotFound>> HandleFindAsync(
        int id, IKeywordQueries queries, CancellationToken cancellationToken) =>
        await queries.FindAsync(id, cancellationToken) is { } keyword
            ? TypedResults.Ok(ToResponse(keyword))
            : TypedResults.NotFound();

    private static async Task<Results<Accepted, NotFound, ProblemHttpResult>> HandleRequestGenerationAsync(
        int id, KeywordRegistry registry, CancellationToken cancellationToken) =>
        await registry.RequestGenerationAsync(id, cancellationToken) switch
        {
            GenerationRequestResult.Requested => TypedResults.Accepted($"{Route}/{id}"),
            GenerationRequestResult.NotFound => TypedResults.NotFound(),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Term cloud already generated.",
                detail: "Only a pending or failed keyword can have its term cloud generated."),
        };

    private static async Task<Results<NoContent, NotFound>> HandleRemoveAsync(
        int id, KeywordRegistry registry, CancellationToken cancellationToken) =>
        await registry.RemoveAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound();

    private static KeywordResponse ToResponse(KeywordSummary keyword) =>
        new(
            keyword.Id,
            keyword.Text,
            keyword.Description,
            keyword.Status.ToString(),
            keyword.RegisteredAt,
            ChannelEndpoints.ToResponseOrNull(keyword.Channel));

    private static KeywordDetailsResponse ToResponse(KeywordDetails details) =>
        new(
            details.Keyword.Id,
            details.Keyword.Text,
            details.Keyword.Description,
            details.Keyword.Status.ToString(),
            details.Keyword.RegisteredAt,
            [.. details.Terms.Select(term => new KeywordTermResponse(term.Term, term.Kind.ToString(), term.Weight))],
            details.GenerationAttempts,
            details.FailureReason?.ToString(),
            details.CloudModel,
            details.CloudGeneratedAt,
            ChannelEndpoints.ToResponseOrNull(details.Keyword.Channel));
}
