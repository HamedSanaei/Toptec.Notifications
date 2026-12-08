using Microsoft.Data.SqlClient;
using System.Data;
using Toptec.Notifications.Application.Enums;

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
    /// Applies every versioned SQL migration in filename order to the isolated test database.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel script reads and SQL execution.</param>
    /// <returns>A task completing when all scripts have been applied.</returns>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        foreach (var path in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "migrations"), "V*.sql").Order(StringComparer.Ordinal))
        {
            await SqlScriptRunner.ExecuteAsync(ConnectionString, await File.ReadAllTextAsync(path, cancellationToken), cancellationToken);
        }
    }

    /// <summary>
    /// Reads the persisted test rows using independent ADO.NET queries, without using the production store.
    /// </summary>
    /// <param name="cancellationToken">Token for database I/O.</param>
    /// <returns>The persisted rows with metadata needed by lifecycle assertions.</returns>
    public async Task<List<OutboxRow>> ReadRowsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT [Id], [SourceSystem], [IdempotencyKey], [Status], [AttemptCount],
                   [LockToken], [LockedUntil], [NextAttemptAt], [LastErrorCode], [ProviderMessageId],
                   [SentAt], [UpdatedAt]
            FROM [notifications].[OutboxMessages];
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<OutboxRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new OutboxRow(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                (NotificationOutboxStatus)reader.GetByte(3), reader.GetInt32(4),
                reader.IsDBNull(5) ? null : reader.GetGuid(5),
                reader.IsDBNull(6) ? null : reader.GetFieldValue<DateTimeOffset>(6),
                reader.IsDBNull(7) ? null : reader.GetFieldValue<DateTimeOffset>(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetFieldValue<DateTimeOffset>(10),
                reader.GetFieldValue<DateTimeOffset>(11)));
        }
        return rows;
    }

    /// <summary>
    /// Executes a trusted test-only SQL mutation using explicitly typed parameters.
    /// </summary>
    /// <param name="sql">Fixed SQL statement authored by the test.</param>
    /// <param name="parameters">SQL parameters supplied by the test; never concatenate external data.</param>
    /// <returns>A task that completes after the mutation.</returns>
    public async Task ExecuteAsync(string sql, params SqlParameter[] parameters)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parameters);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Minimal independent read model used to assert the persisted state of an outbox row.
    /// </summary>
    public sealed record OutboxRow(Guid Id, string SourceSystem, string IdempotencyKey,
        NotificationOutboxStatus Status, int AttemptCount, Guid? LockToken,
        DateTimeOffset? LockedUntil, DateTimeOffset? NextAttemptAt, string? LastErrorCode,
        string? ProviderMessageId, DateTimeOffset? SentAt, DateTimeOffset UpdatedAt);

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
