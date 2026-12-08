using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Toptec.Notifications.Infrastructure.Persistence;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Owns an isolated temporary database for SQL Server integration tests.
/// </summary>
/// <remarks>
/// Requires TOPTEC_NOTIFICATIONS_TEST_CONNECTION_STRING with permission to create and drop test databases. Dispose asynchronously to remove the database.
/// </remarks>
internal sealed class SqlServerDatabase : IAsyncDisposable
{
    private readonly string _masterConnectionString;

    /// <summary>
    /// Captures the generated database name and both master and test database connections.
    /// </summary>
    /// <param name="databaseName">Unique generated name of the temporary database.</param>
    /// <param name="masterConnectionString">Connection string targeting master for database creation and removal.</param>
    /// <param name="connectionString">SQL Server connection string; do not expose credentials.</param>
    private SqlServerDatabase(
        string databaseName,
        string masterConnectionString,
        string connectionString)
    {
        DatabaseName = databaseName;
        _masterConnectionString = masterConnectionString;
        ConnectionString = connectionString;
    }

    /// <summary>
    /// Gets the unique generated database name used by this test fixture.
    /// </summary>
    public string DatabaseName { get; }

    /// <summary>
    /// Gets the connection string targeting the isolated database.
    /// </summary>
    public string ConnectionString { get; }

    /// <summary>
    /// Creates an isolated database using the configured master connection.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding a disposable test database fixture.</returns>
    /// <exception cref="ArgumentException">The test connection string is absent or invalid.</exception>
    /// <exception cref="Microsoft.Data.SqlClient.SqlException">The test database cannot be created.</exception>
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

    /// <summary>
    /// Builds a context targeting the fixture's database and migration history.
    /// </summary>
    /// <returns>A new context owned by the test caller.</returns>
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

    /// <summary>
    /// Applies migrations to this isolated test database.
    /// </summary>
    /// <remarks>
    /// For tests only; production migrations are applied externally.
    /// </remarks>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var context = CreateDbContext();
        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>
    /// Drops the generated test database, terminating connections if needed.
    /// </summary>
    /// <remarks>
    /// Destructive only to the uniquely generated test database. Requires master database access.
    /// </remarks>
    /// <returns>A value task completing after cleanup.</returns>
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
