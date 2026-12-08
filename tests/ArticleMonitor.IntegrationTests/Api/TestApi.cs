using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.IntegrationTests.Api;

/// <summary>The real API (Program.cs, middleware, SQL Server) in memory, on a fresh database.</summary>
internal sealed class TestApi : IAsyncDisposable
{
    public const string ApiKeyHeader = "X-Api-Key";
    public const string ApiKey = "integration-tests-key-0123456789abcdef";

    private readonly WebApplicationFactory<Program> _factory;

    private TestApi(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        Client = CreateClient(ApiKey);
    }

    /// <summary>A client holding the right key.</summary>
    public HttpClient Client { get; }

    public static async Task<TestApi> StartAsync(SqlServerFixture sql, CancellationToken cancellationToken)
    {
        // Not Development, so user-secrets stay out.
        var factory = CreateFactory("Testing", sql.ConnectionStringForNewDatabase());

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ArticleMonitorDbContext>();
            await db.Database.MigrateAsync(cancellationToken);
        }

        return new TestApi(factory);
    }

    /// <summary>The API in <paramref name="environment"/>, without migrating its database.</summary>
    public static WebApplicationFactory<Program> CreateFactory(string environment, string connectionString) =>
        // UseSetting, rather than ConfigureAppConfiguration, because Program.cs reads the connection string while
        // building the app, before configuration added that way is applied. The empty OTLP endpoint keeps the
        // test logs out of Seq, even in Development.
        new WebApplicationFactory<Program>().WithWebHostBuilder(web => web
            .UseEnvironment(environment)
            .UseSetting("ConnectionStrings:ArticleMonitor", connectionString)
            .UseSetting("Api:Key", ApiKey)
            .UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", string.Empty));

    /// <summary>Direct access to the API's database, to set up states only the worker produces.</summary>
    public async Task<T> WithDbAsync<T>(Func<ArticleMonitorDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ArticleMonitorDbContext>());
    }

    public HttpClient CreateClient(string? apiKey)
    {
        var client = _factory.CreateClient();
        if (apiKey is not null) client.DefaultRequestHeaders.Add(ApiKeyHeader, apiKey);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _factory.DisposeAsync();
    }
}
