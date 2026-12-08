using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// Design-time factory used only by EF Core migration tooling.
/// It never opens a database connection.
/// </summary>
public sealed class NotificationsDbContextFactory
    : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\MSSQLLocalDB;Database=NotificationsDesignTime;Integrated Security=true;TrustServerCertificate=true",
                sqlServer => sqlServer.MigrationsHistoryTable(
                    NotificationsDbContext.MigrationsHistoryTableName,
                    NotificationsDbContext.SchemaName))
            .Options;

        return new NotificationsDbContext(options);
    }
}
