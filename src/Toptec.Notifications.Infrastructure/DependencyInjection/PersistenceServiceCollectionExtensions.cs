using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Infrastructure.Persistence;
using Toptec.Notifications.Infrastructure.Persistence.Repositories;

namespace Toptec.Notifications.Infrastructure.DependencyInjection;

/// <summary>
/// Registers SQL Server persistence services without connecting to the database.
/// </summary>
public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddNotificationsPersistence(
        this IServiceCollection services,
        string connectionString)
        => AddNotificationsPersistence(services, connectionString, null);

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
