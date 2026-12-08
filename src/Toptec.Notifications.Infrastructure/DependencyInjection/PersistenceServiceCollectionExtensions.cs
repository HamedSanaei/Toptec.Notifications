using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Infrastructure.Persistence;
using Toptec.Notifications.Infrastructure.Persistence.Repositories;

namespace Toptec.Notifications.Infrastructure.DependencyInjection;

/// <summary>
/// Registers the EF Core SQL Server persistence boundary without performing runtime I/O.
/// </summary>
/// <remarks>
/// The unfiltered overload is intended for low-level tooling. Hosted consumers should use the source-scoped overload.
/// </remarks>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers an unfiltered scoped SQL Server context and outbox store.
    /// </summary>
    /// <remarks>
    /// This overload grants cross-source access and is intended for trusted low-level tooling. Hosted consumers should use the overload that takes a source identity. Registration does not connect or migrate.
    /// </remarks>
    /// <param name="services">Service collection to configure during host registration.</param>
    /// <param name="connectionString">SQL Server connection string; do not expose credentials.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentException">The connection string is blank or invalid.</exception>
    /// <exception cref="ArgumentNullException">The service collection is null.</exception>
    /// <example>
    /// <code>
    /// services.AddNotificationsPersistence(connectionString);
    /// </code>
    /// </example>
    public static IServiceCollection AddNotificationsPersistence(
        this IServiceCollection services,
        string connectionString)
        => AddNotificationsPersistence(services, connectionString, null);

    /// <summary>
    /// Registers a scoped database context and outbox store using a non-enlisted SQL connection.
    /// </summary>
    /// <remarks>
    /// Configures the dedicated migration history table. A null source filter enables cross-source access and should only be used by trusted tools; hosted consumers pass their configured source. No migration or database connection occurs at registration.
    /// </remarks>
    /// <param name="services">Service collection to configure during host registration.</param>
    /// <param name="connectionString">SQL Server connection string; do not expose credentials.</param>
    /// <param name="sourceSystem">Exact source to restrict claims and transitions, or null for trusted unfiltered access.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentException">The connection string is blank or invalid.</exception>
    /// <exception cref="ArgumentNullException">The service collection is null.</exception>
    /// <example>
    /// <code>
    /// services.AddNotificationsPersistence(connectionString, "InsuranceAI");
    /// </code>
    /// </example>
    public static IServiceCollection AddNotificationsPersistence(
        this IServiceCollection services,
        string connectionString,
        string? sourceSystem)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        var connectionStringBuilder = new SqlConnectionStringBuilder(connectionString)
        {
            Enlist = false
        };

        services.AddDbContext<NotificationsDbContext>(options =>
            options.UseSqlServer(
                connectionStringBuilder.ConnectionString,
                sqlServer => sqlServer.MigrationsHistoryTable(
                    NotificationsDbContext.MigrationsHistoryTableName,
                    NotificationsDbContext.SchemaName)));

        services.AddScoped<INotificationOutboxStore>(provider => new SqlServerNotificationOutboxStore(
            provider.GetRequiredService<NotificationsDbContext>(),
            provider.GetService<ILogger<SqlServerNotificationOutboxStore>>(),
            sourceSystem));

        return services;
    }
}
