using System.Diagnostics.Metrics;
using ArticleMonitor.Application.Operations;

namespace ArticleMonitor.Worker;

/// <summary>
/// Records the space of the database files as a metric. The size changes slowly and the query reads only the server's
/// metadata, so every few minutes is enough. A failed read is retried at the next check without an alert: the metric
/// is information, not an incident.
/// </summary>
public sealed partial class DatabaseSizeWorker : BackgroundService
{
    public const string MeterName = "ArticleMonitor.Worker";

    internal const string InstrumentName = "articlemonitor.database.size";

    internal static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);

    private const string FileTag = "file";
    private const string SpaceTag = "space";

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _clock;
    private readonly ILogger<DatabaseSizeWorker> _logger;
    private readonly Gauge<long> _size;

    public DatabaseSizeWorker(
        IServiceScopeFactory scopes, IMeterFactory meters, TimeProvider clock, ILogger<DatabaseSizeWorker> logger)
    {
        ArgumentNullException.ThrowIfNull(meters);

        _scopes = scopes;
        _clock = clock;
        _logger = logger;
        _size = meters.Create(MeterName).CreateGauge<long>(
            InstrumentName,
            unit: "By",
            description: "Space of the database files: allocated on disk, and used by the data or the log.");
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval, _clock);
        do
        {
            await TickAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<DatabaseFileSize> files;
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            files = await scope.ServiceProvider.GetRequiredService<IOperationsQueries>()
                .GetDatabaseSizeAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReadFailed(_logger, exception);
            return;
        }

        foreach (var file in files) Record(file);
    }

    private void Record(DatabaseFileSize file)
    {
        var kind = new KeyValuePair<string, object?>(FileTag, file.Kind.ToString().ToLowerInvariant());
        _size.Record(file.AllocatedBytes, kind, new KeyValuePair<string, object?>(SpaceTag, "allocated"));
        _size.Record(file.UsedBytes, kind, new KeyValuePair<string, object?>(SpaceTag, "used"));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database size not read; trying again at the next check")]
    private static partial void LogReadFailed(ILogger logger, Exception exception);
}
