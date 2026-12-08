using Microsoft.EntityFrameworkCore;
using Toptec.Notifications.Infrastructure.Persistence.Entities;

namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// EF Core model and migration boundary for the fixed notifications schema.
/// </summary>
public sealed class NotificationsDbContext : DbContext
{
    public const string SchemaName = "notifications";
    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";
    public const int CurrentSchemaVersion = 1;
    public const string SchemaComponent = "Toptec.Notifications";

    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options)
        : base(options)
    {
    }

    public DbSet<OutboxMessageEntity> OutboxMessages => Set<OutboxMessageEntity>();

    public DbSet<SchemaVersionEntity> SchemaVersions => Set<SchemaVersionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);
    }
}
