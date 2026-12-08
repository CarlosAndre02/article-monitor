using ArticleMonitor.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.IntegrationTests.Persistence;

public class MigrationTests
{
    /// <summary>
    /// The database is built from the migrations, not from the EF configuration: a configuration change without a
    /// migration would leave the schema behind, and no other test would notice.
    /// </summary>
    [Fact]
    public void The_migrations_match_the_model()
    {
        var options = new DbContextOptionsBuilder<ArticleMonitorDbContext>()
            .UseSqlServer("Server=unused")
            .Options;
        using var db = new ArticleMonitorDbContext(options);

        Assert.False(db.Database.HasPendingModelChanges());
    }
}
