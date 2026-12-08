using Microsoft.EntityFrameworkCore;
using Toptec.Notifications.Infrastructure.Persistence.Entities;

namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// Defines the isolated EF Core model and migration boundary for Notifications.
/// </summary>
/// <remarks>
/// DbContext instances are not thread-safe. Use one scoped instance per claim or delivery; runtime code must not migrate automatically.
/// </remarks>
public sealed class NotificationsDbContext : DbContext
{
    /// <summary>
    /// The fixed SQL schema containing Notifications objects.
    /// </summary>
    public const string SchemaName = "notifications";
    /// <summary>
    /// The dedicated EF migration history table within the notifications schema.
    /// </summary>
    public const string MigrationsHistoryTableName = "__EFMigrationsHistory";
    /// <summary>
    /// The logical version expected by the current worker.
    /// </summary>
    public const int CurrentSchemaVersion = 1;
    /// <summary>
    /// The component key used to locate the logical schema version marker.
    /// </summary>
    public const string SchemaComponent = "Toptec.Notifications";

    /// <summary>
    /// Creates a context using the supplied EF Core options without opening a connection.
    /// </summary>
    /// <param name="options">EF Core context options specifying SQL Server and the migration history configuration.</param>
    public NotificationsDbContext(DbContextOptions<NotificationsDbContext> options)
        : base(options)
    {
    }

    /// <summary>
    /// Gets the set of persisted notification rows.
    /// </summary>
    public DbSet<OutboxMessageEntity> OutboxMessages => Set<OutboxMessageEntity>();

    /// <summary>
    /// Gets the set of schema compatibility markers.
    /// </summary>
    public DbSet<SchemaVersionEntity> SchemaVersions => Set<SchemaVersionEntity>();

    /// <summary>
    /// Applies the default schema and explicit entity mappings to the EF Core model.
    /// </summary>
    /// <param name="modelBuilder">EF Core model builder for the Notifications schema.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);
    }
}
