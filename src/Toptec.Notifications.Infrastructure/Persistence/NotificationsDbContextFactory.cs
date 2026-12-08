using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// Provides a design-time context for EF migration tooling.
/// </summary>
/// <remarks>
/// The placeholder LocalDB connection is used to configure SQL Server and is not opened by this factory. Do not use it as runtime configuration.
/// </remarks>
public sealed class NotificationsDbContextFactory
    : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    /// <summary>
    /// Constructs the design-time SQL Server context and migration history configuration.
    /// </summary>
    /// <param name="args">Command-line arguments supplied by EF; currently ignored.</param>
    /// <returns>A new context owned by the tooling.</returns>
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
