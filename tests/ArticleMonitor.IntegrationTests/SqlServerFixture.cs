using ArticleMonitor.IntegrationTests;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

[assembly: AssemblyFixture(typeof(SqlServerFixture))]

namespace ArticleMonitor.IntegrationTests;

/// <summary>One SQL Server container for the whole test run; each test works on its own database.</summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // The same version as compose.yaml, so the tests run on the engine the application runs on.
    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04").Build();

    public string ConnectionStringForNewDatabase() =>
        new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = $"article_monitor_{Guid.NewGuid():N}",
        }.ConnectionString;

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
