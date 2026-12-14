using ArticleMonitor.Infrastructure;
using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class PersistenceRegistrationTests
{
    [Fact]
    public void A_database_retry_is_logged_as_a_warning()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ArticleMonitor"] = "Server=localhost;Database=ArticleMonitor",
            })
            .Build();
        using var services = new ServiceCollection().AddPersistence(configuration).BuildServiceProvider();
        using var scope = services.CreateScope();

        var options = scope.ServiceProvider.GetRequiredService<DbContextOptions<ArticleMonitorDbContext>>();

        var warnings = options.FindExtension<CoreOptionsExtension>()!.WarningsConfiguration;
        Assert.Equal(LogLevel.Warning, warnings.GetLevel(CoreEventId.ExecutionStrategyRetrying));
    }
}
