using ArticleMonitor.Api.Keywords;
using ArticleMonitor.Application.Search;
using ArticleMonitor.Contracts.Search;
using ArticleMonitor.Domain.Scoring;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ArticleMonitor.Api.Search;

/// <summary>Turns the search requests into the use case and its results into HTTP. No rule lives here.</summary>
internal static class SearchEndpoints
{
    public const int DefaultPageSize = 5;
    public const int MaxPageSize = 25;

    private static readonly string PageSizeRule = $"Use 1 to {MaxPageSize}.";

    private static readonly string MinRelevanceRule =
        $"Use {RelevantArticleSearch.MinRelevance} to {RelevantArticleSearch.MaxRelevance}.";

    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet($"{KeywordEndpoints.Route}/{{id:int}}/articles", HandleSearchAsync)
            .WithTags("Search")
            .WithSummary(
                "Lists the articles of a keyword with a relevance of at least min, most recently collected first, "
                + "one page at a time.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);

        return routes;
    }

    /// <param name="min">From 0 to 1; the configured default when omitted.</param>
    /// <param name="after">The <c>nextAfter</c> of the previous page.</param>
    private static async Task<Results<Ok<RelevantArticlePageResponse>, ValidationProblem, NotFound, ProblemHttpResult>>
        HandleSearchAsync(
            int id,
            decimal? min,
            int? limit,
            long? after,
            RelevantArticleSearch search,
            CancellationToken cancellationToken)
    {
        var pageSize = limit ?? DefaultPageSize;

        var errors = new Dictionary<string, string[]>();
        if (pageSize is < 1 or > MaxPageSize) errors["limit"] = [PageSizeRule];
        if (min is < RelevantArticleSearch.MinRelevance or > RelevantArticleSearch.MaxRelevance)
            errors["min"] = [MinRelevanceRule];
        if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

        return await search.SearchAsync(id, min, after, pageSize, cancellationToken) switch
        {
            SearchResult.Found found => TypedResults.Ok(ToResponse(found)),
            SearchResult.KeywordNotFound => TypedResults.NotFound(),
            _ => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Keyword not ready.",
                detail: "The keyword has no term cloud yet, so no article was scored for it."),
        };
    }

    private static RelevantArticlePageResponse ToResponse(SearchResult.Found found) =>
        new(found.Keyword, [.. found.Page.Items.Select(ToResponse)], found.Page.NextBeforeId, found.MinRelevance);

    /// <summary>An article as every endpoint shows it.</summary>
    public static RelevantArticleResponse ToResponse(RelevantArticle article) =>
        new(
            article.ArticleId,
            article.Url,
            article.Title,
            article.Excerpt,
            article.Source,
            article.PublishedAt,
            article.CollectedAt,
            article.Relevance,
            article.Lexical,
            article.Semantic,
            [.. article.Matches.Select(ToResponse)]);

    private static TermMatchResponse ToResponse(TermMatch match) =>
        new(match.Term, match.Title, match.Lead, match.Body);
}
