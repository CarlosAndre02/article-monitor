using ArticleMonitor.Application;
using ArticleMonitor.Application.Collection;
using ArticleMonitor.Application.Extraction;
using ArticleMonitor.Application.Pages;
using ArticleMonitor.Application.Sources;
using ArticleMonitor.Infrastructure;
using ArticleMonitor.Infrastructure.Alerts;
using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.IntegrationTests.Collection;

/// <summary>
/// The real application wiring (use cases, repositories, SQL Server) with a fake source module and fake pages,
/// on a fresh database.
/// </summary>
internal sealed class TestApplication : IAsyncDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 11, 10, 9, 30, 0, TimeSpan.FromHours(-3));

    private readonly ServiceProvider _services;

    private TestApplication(ServiceProvider services, FakeTimeProvider clock, FakeModule module, RecordedLogs logs)
    {
        _services = services;
        Clock = clock;
        Module = module;
        Logs = logs;
    }

    public FakeTimeProvider Clock { get; }

    public FakeModule Module { get; }

    public RecordedLogs Logs { get; }

    public ICollectionCycle Cycle => _services.GetRequiredService<ICollectionCycle>();

    public static async Task<TestApplication> StartAsync(SqlServerFixture sql, CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArticleMonitor"] = sql.ConnectionStringForNewDatabase(),
                ["Collector:Schedule:Times:0"] = "08:00",
                ["Collector:Schedule:Times:1"] = "16:00",
                ["Collector:Schedule:TimeZone"] = "America/Sao_Paulo",
                ["Collector:Http:UserAgent"] = "article-monitor-tests/1.0",
            })
            .Build();

        var clock = new FakeTimeProvider(Start);
        var module = new FakeModule();
        var logs = new RecordedLogs();
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging(logging => logging.AddProvider(logs))
            .AddSingleton<TimeProvider>(clock)
            .AddCollection()
            .AddInfrastructure(configuration)
            .AddOpsAlerts()
            .AddSingleton<ISourceModule>(module)
            .AddSingleton<IPageFetcher, FakePages>()
            .AddSingleton<IFallbackContentExtractor, NoFallback>()
            .BuildServiceProvider(validateScopes: true);

        var app = new TestApplication(services, clock, module, logs);
        await app.WithDbAsync(db => db.Database.MigrateAsync(cancellationToken));
        return app;
    }

    public async Task WithDbAsync(Func<ArticleMonitorDbContext, Task> action)
    {
        await using var scope = _services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<ArticleMonitorDbContext>());
    }

    public async Task<T> WithDbAsync<T>(Func<ArticleMonitorDbContext, Task<T>> query)
    {
        await using var scope = _services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ArticleMonitorDbContext>());
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();
}
