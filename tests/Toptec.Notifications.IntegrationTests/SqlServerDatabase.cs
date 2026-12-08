using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Toptec.Notifications.Infrastructure.Persistence;

namespace Toptec.Notifications.IntegrationTests;

internal sealed class SqlServerDatabase : IAsyncDisposable
{
    private readonly string _masterConnectionString;

    private SqlServerDatabase(
        string databaseName,
        string masterConnectionString,
        string connectionString)
    {
        DatabaseName = databaseName;
        _masterConnectionString = masterConnectionString;
        ConnectionString = connectionString;
    }

    public string DatabaseName { get; }

    public string ConnectionString { get; }

    public static async Task<SqlServerDatabase> CreateAsync(
        CancellationToken cancellationToken = default)
    {
        var configuredConnectionString = Environment.GetEnvironmentVariable(
            "TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING");

        ArgumentException.ThrowIfNullOrWhiteSpace(configuredConnectionString);

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnectionString)
        {
            InitialCatalog = "master",
            Enlist = false
        };

        var databaseName = $"ToptecNotifications_{Guid.NewGuid():N}";

        await using (var connection = new SqlConnection(masterBuilder.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE [{databaseName}];";
            command.CommandTimeout = 60;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        var databaseBuilder = new SqlConnectionStringBuilder(masterBuilder.ConnectionString)
        {
            InitialCatalog = databaseName
        };

        return new SqlServerDatabase(
            databaseName,
            masterBuilder.ConnectionString,
            databaseBuilder.ConnectionString);
    }

    public NotificationsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlServer(
                ConnectionString,
                sqlServer => sqlServer.MigrationsHistoryTable(
                    NotificationsDbContext.MigrationsHistoryTableName,
                    NotificationsDbContext.SchemaName))
            .Options;

        return new NotificationsDbContext(options);
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var context = CreateDbContext();
        await context.Database.MigrateAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await using var connection = new SqlConnection(_masterConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            IF DB_ID(N'{DatabaseName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{DatabaseName}];
            END;
            """;
        command.CommandTimeout = 60;
        await command.ExecuteNonQueryAsync();
    }
}
