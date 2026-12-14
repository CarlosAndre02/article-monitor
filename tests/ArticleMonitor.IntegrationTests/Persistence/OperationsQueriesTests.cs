using ArticleMonitor.Application.Operations;
using ArticleMonitor.Infrastructure.Persistence.Queries;
using ArticleMonitor.IntegrationTests.Collection;

namespace ArticleMonitor.IntegrationTests.Persistence;

public class OperationsQueriesTests(SqlServerFixture sql)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_the_space_of_the_data_and_log_files()
    {
        await using var app = await TestApplication.StartAsync(sql, Ct);

        var files = await app.WithDbAsync(db => new OperationsQueries(db).GetDatabaseSizeAsync(Ct));

        Assert.Equal(
            [DatabaseFileKind.Data, DatabaseFileKind.Log], files.Select(file => file.Kind).Order());
        Assert.All(files, file =>
        {
            Assert.InRange(file.UsedBytes, 1, file.AllocatedBytes);
            Assert.Equal(0, file.AllocatedBytes % (8 * 1024));
        });
    }
}
