using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArticleMonitor.Contracts.Channels;
using ArticleMonitor.Contracts.Keywords;
using ArticleMonitor.Contracts.Operations;
using ArticleMonitor.Contracts.Search;
using Polly;

namespace ArticleMonitor.Bot.Api;

/// <summary>
/// The API's routes, with every answer turned into an <see cref="ApiResult{T}"/>: it never throws for HTTP.
/// </summary>
internal sealed partial class ArticleMonitorApiClient(HttpClient http, ILogger<ArticleMonitorApiClient> logger)
{
    private const string Keywords = "keywords";
    private const string Deliveries = "channels/deliveries";
    private const string Status = "status";

    public Task<ApiResult<KeywordResponse>> RegisterKeywordAsync(
        string text, string? description, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.PostAsJsonAsync(Keywords, new RegisterKeywordRequest(text, description), cancellationToken),
            ReadAsync<KeywordResponse>,
            cancellationToken);

    /// <param name="search">The start of the keywords to list, ignoring case and accents; all when null.</param>
    public Task<ApiResult<KeywordPageResponse>> ListKeywordsAsync(
        int? after, int limit, string? search, CancellationToken cancellationToken)
    {
        var query = Query(
            ("limit", Invariant(limit)),
            ("after", after?.ToString(CultureInfo.InvariantCulture)),
            ("search", search));
        return SendAsync(
            () => http.GetAsync(Keywords + query, cancellationToken),
            ReadAsync<KeywordPageResponse>,
            cancellationToken);
    }

    public Task<ApiResult<KeywordDetailsResponse>> FindKeywordAsync(int id, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.GetAsync($"{Keywords}/{Invariant(id)}", cancellationToken),
            ReadAsync<KeywordDetailsResponse>,
            cancellationToken);

    public Task<ApiResult<Done>> RequestGenerationAsync(int id, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.PostAsync($"{Keywords}/{Invariant(id)}/generation", content: null, cancellationToken),
            NoContentAsync,
            cancellationToken);

    public Task<ApiResult<Done>> RemoveKeywordAsync(int id, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.DeleteAsync($"{Keywords}/{Invariant(id)}", cancellationToken),
            NoContentAsync,
            cancellationToken);

    /// <param name="minRelevance">From 0 to 1; the API's default when null.</param>
    public Task<ApiResult<RelevantArticlePageResponse>> SearchAsync(
        int keywordId, decimal? minRelevance, long? after, int limit, CancellationToken cancellationToken)
    {
        var query = Query(
            ("min", minRelevance?.ToString(CultureInfo.InvariantCulture)),
            ("limit", Invariant(limit)),
            ("after", after?.ToString(CultureInfo.InvariantCulture)));
        return SendAsync(
            () => http.GetAsync($"{Keywords}/{Invariant(keywordId)}/articles{query}", cancellationToken),
            ReadAsync<RelevantArticlePageResponse>,
            cancellationToken);
    }

    /// <param name="minRelevance">From 0 to 1; the API's default when null.</param>
    public Task<ApiResult<KeywordChannelResponse>> LinkChannelAsync(
        int keywordId, ulong channelId, decimal? minRelevance, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.PutAsJsonAsync(
                ChannelOf(keywordId), new LinkChannelRequest(channelId, minRelevance), cancellationToken),
            ReadAsync<KeywordChannelResponse>,
            cancellationToken);

    public Task<ApiResult<Done>> UnlinkChannelAsync(int keywordId, CancellationToken cancellationToken) =>
        SendAsync(() => http.DeleteAsync(ChannelOf(keywordId), cancellationToken), NoContentAsync, cancellationToken);

    public Task<ApiResult<StatusResponse>> GetStatusAsync(CancellationToken cancellationToken) =>
        SendAsync(() => http.GetAsync(Status, cancellationToken), ReadAsync<StatusResponse>, cancellationToken);

    public Task<ApiResult<ChannelDeliveryResponse[]>> ListDeliveriesAsync(CancellationToken cancellationToken) =>
        SendAsync(
            () => http.GetAsync(Deliveries, cancellationToken),
            ReadAsync<ChannelDeliveryResponse[]>,
            cancellationToken);

    public Task<ApiResult<Done>> AcknowledgeDeliveryAsync(
        ChannelDeliveryResponse delivery, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.PostAsJsonAsync(
                $"{ChannelOf(delivery.KeywordId)}/deliveries",
                new AcknowledgeDeliveryRequest(delivery.ChannelId, delivery.Kind, delivery.ThroughArticleId),
                cancellationToken),
            NoContentAsync,
            cancellationToken);

    /// <param name="reason"><c>ChannelNotFound</c> or <c>NoPermission</c>.</param>
    public Task<ApiResult<Done>> PauseChannelAsync(
        int keywordId, ulong channelId, string reason, CancellationToken cancellationToken) =>
        SendAsync(
            () => http.PostAsJsonAsync(
                $"{ChannelOf(keywordId)}/pause", new PauseChannelRequest(channelId, reason), cancellationToken),
            NoContentAsync,
            cancellationToken);

    private async Task<ApiResult<T>> SendAsync<T>(
        Func<Task<HttpResponseMessage>> send,
        Func<HttpContent, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await send();
            return response.StatusCode switch
            {
                HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Accepted or HttpStatusCode.NoContent =>
                    new ApiResult<T>.Ok(await read(response.Content, cancellationToken)),
                HttpStatusCode.NotFound => new ApiResult<T>.NotFound(),
                HttpStatusCode.Conflict => new ApiResult<T>.Conflict(),
                HttpStatusCode.BadRequest =>
                    new ApiResult<T>.Invalid(await InvalidFieldsAsync(response.Content, cancellationToken)),
                _ => Unexpected<T>(response.StatusCode),
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or ExecutionRejectedException
            or OperationCanceledException or JsonException)
        {
            // Rejected: the resilience pipeline gave up (timeout, open circuit). Canceled: the caller's deadline.
            LogUnavailable(logger, exception);
            return new ApiResult<T>.Unavailable();
        }
    }

    private ApiResult<T>.Unavailable Unexpected<T>(HttpStatusCode status)
    {
        if (status == HttpStatusCode.Unauthorized) LogKeyRefused(logger);
        else LogUnexpectedStatus(logger, (int)status);

        return new ApiResult<T>.Unavailable();
    }

    private static async Task<T> ReadAsync<T>(HttpContent content, CancellationToken cancellationToken) =>
        await content.ReadFromJsonAsync<T>(cancellationToken)
        ?? throw new JsonException($"The API answered {typeof(T).Name} with null.");

    private static Task<Done> NoContentAsync(HttpContent content, CancellationToken cancellationToken) =>
        Task.FromResult(default(Done));

    // A ProblemDetails with the refused fields as the keys of "errors".
    private static async Task<IReadOnlyList<string>> InvalidFieldsAsync(
        HttpContent content, CancellationToken cancellationToken)
    {
        var problem = await content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return problem.ValueKind == JsonValueKind.Object
            && problem.TryGetProperty("errors", out var errors)
            && errors.ValueKind == JsonValueKind.Object
                ? [.. errors.EnumerateObject().Select(field => field.Name)]
                : [];
    }

    private static string Query(params (string Name, string? Value)[] parameters)
    {
        var present = parameters
            .Where(parameter => parameter.Value is not null)
            .Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value!)}")
            .ToList();
        return present.Count == 0 ? string.Empty : "?" + string.Join('&', present);
    }

    private static string ChannelOf(int keywordId) => $"{Keywords}/{Invariant(keywordId)}/channel";

    private static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The API is unavailable")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The API refused the key: ArticleMonitorApi:Key must be the API's Api:Key")]
    private static partial void LogKeyRefused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "The API answered an unexpected {StatusCode}")]
    private static partial void LogUnexpectedStatus(ILogger logger, int statusCode);
}
