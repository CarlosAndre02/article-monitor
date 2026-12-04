using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArticleMonitor.Api.Keywords.Contracts;

namespace ArticleMonitor.IntegrationTests.Api;

public class KeywordApiTests(SqlServerFixture sql)
{
    private const string Keywords = "/keywords";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_registered_keyword_is_pending_and_found_at_its_location()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await RegisterAsync(api, "  Inflação ", "Preços ao consumidor");
        var created = await response.Content.ReadFromJsonAsync<KeywordResponse>(Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(
            ("Inflação", "Preços ao consumidor", "Pending"),
            (created!.Text, created.Description, created.Status));
        Assert.Equal($"{Keywords}/{created.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(created, await api.Client.GetFromJsonAsync<KeywordResponse>(response.Headers.Location, Ct));
    }

    [Theory]
    [InlineData("INFLACAO")]
    [InlineData("inflação")]
    public async Task The_same_keyword_ignoring_case_and_accents_is_a_conflict(string again)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        await RegisterAsync(api, "Inflação");

        var response = await RegisterAsync(api, again);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Concurrent_registrations_of_the_same_keyword_store_it_once()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var responses = await Task.WhenAll(RegisterAsync(api, "Selic"), RegisterAsync(api, "selic"));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], responses.Select(r => r.StatusCode).Order());
        Assert.Single((await ListAsync(api, "")).Items);
    }

    [Theory]
    [InlineData("...", null, "text")]
    [InlineData(null, null, "text")]
    [InlineData("Selic", 501, "description")]
    public async Task Invalid_input_is_rejected_naming_the_field(string? text, int? descriptionLength, string field)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var description = descriptionLength is { } length ? new string('a', length) : null;

        var response = await RegisterAsync(api, text, description);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty(field, out _));
        Assert.Empty((await ListAsync(api, "")).Items);
    }

    [Fact]
    public async Task Listing_pages_through_every_keyword_in_registration_order()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        string[] registered = ["Selic", "Inflação", "IPCA", "Copom", "Câmbio"];
        foreach (var keyword in registered) await RegisterAsync(api, keyword);

        var listed = new List<string>();
        var page = await ListAsync(api, "?limit=2");
        listed.AddRange(page.Items.Select(keyword => keyword.Text));
        while (page.NextAfter is { } after)
        {
            page = await ListAsync(api, $"?limit=2&after={after}");
            listed.AddRange(page.Items.Select(keyword => keyword.Text));
        }

        Assert.Equal(registered, listed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_page_size_out_of_bounds_is_rejected(int limit)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);

        var response = await api.Client.GetAsync($"{Keywords}?limit={limit}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ErrorsAsync(response)).TryGetProperty("limit", out _));
    }

    [Fact]
    public async Task A_removed_keyword_is_gone_and_can_be_registered_again()
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        var location = (await RegisterAsync(api, "Selic")).Headers.Location;

        Assert.Equal(HttpStatusCode.NoContent, (await api.Client.DeleteAsync(location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.GetAsync(location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.Client.DeleteAsync(location, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync(api, "Selic")).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-key")]
    [InlineData("integration-tests-key")]
    public async Task Requests_without_the_right_key_are_refused(string? apiKey)
    {
        await using var api = await TestApi.StartAsync(sql, Ct);
        using var client = api.CreateClient(apiKey);

        var list = await client.GetAsync(Keywords, Ct);
        var register = await client.PostAsJsonAsync(Keywords, new RegisterKeywordRequest("Selic", null), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, register.StatusCode);
        Assert.Empty((await ListAsync(api, "")).Items);
    }

    private static Task<HttpResponseMessage> RegisterAsync(TestApi api, string? text, string? description = null) =>
        api.Client.PostAsJsonAsync(Keywords, new RegisterKeywordRequest(text, description), Ct);

    private static async Task<KeywordPageResponse> ListAsync(TestApi api, string query) =>
        (await api.Client.GetFromJsonAsync<KeywordPageResponse>(Keywords + query, Ct))!;

    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
}
