using System.Diagnostics.Metrics;
using ArticleMonitor.Application.Operations;
using ArticleMonitor.UnitTests.Application;
using ArticleMonitor.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.UnitTests.Worker;

public sealed class DatabaseSizeWorkerTests : IDisposable
{
    private readonly ScriptedOperationsQueries _queries = new();
    private readonly RecordingLogger<DatabaseSizeWorker> _logger = new();
    private readonly List<(long Bytes, string? File, string? Space)> _measurements = [];
    private readonly ServiceProvider _services;
    private readonly MeterListener _listener = new();
    private readonly DatabaseSizeWorker _worker;

    public DatabaseSizeWorkerTests()
    {
        _services = new ServiceCollection()
            .AddMetrics()
            .AddScoped<IOperationsQueries>(_ => _queries)
            .BuildServiceProvider();
        var meters = _services.GetRequiredService<IMeterFactory>();

        // Only this test's meter: other tests may create meters with the same name at the same time.
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Meter.Scope == meters && instrument.Name == DatabaseSizeWorker.InstrumentName)
                listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((_, bytes, tags, _) =>
        {
            string? file = null, space = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "file") file = tag.Value as string;
                if (tag.Key == "space") space = tag.Value as string;
            }

            _measurements.Add((bytes, file, space));
        });
        _listener.Start();

        _worker = new DatabaseSizeWorker(
            _services.GetRequiredService<IServiceScopeFactory>(), meters, TimeProvider.System, _logger);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Records_the_allocated_and_used_space_of_each_file()
    {
        _queries.Files =
        [
            new DatabaseFileSize(DatabaseFileKind.Data, AllocatedBytes: 75_497_472, UsedBytes: 18_087_936),
            new DatabaseFileSize(DatabaseFileKind.Log, AllocatedBytes: 75_497_472, UsedBytes: 9_732_096),
        ];

        await _worker.TickAsync(Ct);

        Assert.Equal(
            [
                (75_497_472, "data", "allocated"),
                (18_087_936, "data", "used"),
                (75_497_472, "log", "allocated"),
                (9_732_096, "log", "used"),
            ],
            _measurements);
    }

    [Fact]
    public async Task A_failed_read_is_logged_and_records_nothing()
    {
        _queries.Failure = new InvalidOperationException("The database is not reachable.");

        await _worker.TickAsync(Ct);

        Assert.Empty(_measurements);
        Assert.Equal(
            [(LogLevel.Warning, "Database size not read; trying again at the next check")], _logger.Entries);
    }

    public void Dispose()
    {
        _listener.Dispose();
        _worker.Dispose();
        _services.Dispose();
    }

    private sealed class ScriptedOperationsQueries : IOperationsQueries
    {
        public IReadOnlyList<DatabaseFileSize> Files { get; set; } = [];

        public Exception? Failure { get; set; }

        public Task<OperationsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<DatabaseFileSize>> GetDatabaseSizeAsync(CancellationToken cancellationToken) =>
            Failure is null ? Task.FromResult(Files) : Task.FromException<IReadOnlyList<DatabaseFileSize>>(Failure);
    }
}
