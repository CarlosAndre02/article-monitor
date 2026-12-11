using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ArticleMonitor.IntegrationTests.Api;

/// <summary>Serving the specification touches no database, so these tests need no SQL Server.</summary>
public class OpenApiTests
{
    private const string SpecificationPath = "/openapi/v1.json";
    private const string ReferencePagePath = "/scalar";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_serves_the_specification_without_the_key()
    {
        await using var api = Start("Development");
        using var client = api.CreateClient();

        var response = await client.GetAsync(SpecificationPath, Ct);
        using var specification = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = specification.RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(root.GetProperty("paths").TryGetProperty("/keywords", out _));
        Assert.True(root.GetProperty("paths").TryGetProperty("/keywords/{id}", out _));
        Assert.True(root.GetProperty("paths").TryGetProperty("/keywords/{id}/articles", out _));
        Assert.True(root.GetProperty("paths").TryGetProperty("/keywords/{id}/channel", out _));
        Assert.True(root.GetProperty("paths").TryGetProperty("/channels/deliveries", out _));
        Assert.True(root.GetProperty("paths").TryGetProperty("/status", out _));
        Assert.Equal(
            TestApi.ApiKeyHeader,
            root.GetProperty("components").GetProperty("securitySchemes").GetProperty("ApiKey")
                .GetProperty("name").GetString());
    }

    [Fact]
    public async Task Development_serves_the_reference_page_without_the_key()
    {
        await using var api = Start("Development");
        using var client = api.CreateClient();

        var response = await client.GetAsync(ReferencePagePath, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(SpecificationPath)]
    [InlineData(ReferencePagePath)]
    public async Task Other_environments_do_not_expose_them(string path)
    {
        await using var api = Start("Production");
        using var client = api.CreateClient();
        client.DefaultRequestHeaders.Add(TestApi.ApiKeyHeader, TestApi.ApiKey);

        var response = await client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static WebApplicationFactory<Program> Start(string environment) =>
        TestApi.CreateFactory(environment, connectionString: "Server=unused");
}
