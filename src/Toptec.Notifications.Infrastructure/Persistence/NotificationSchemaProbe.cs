using Microsoft.Data.SqlClient;

namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// Checks SQL connectivity and the logical schema version without applying migrations.
/// </summary>
/// <remarks>
/// The caller owns returned connections. The schema check verifies required tables and the version marker, not every column or permission.
/// </remarks>
/// <param name="connectionString">SQL Server connection string; keep credentials private.</param>
public sealed class NotificationSchemaProbe(string connectionString)
{
    /// <summary>
    /// Opens a non-enlisted SQL connection and disposes it on failure.
    /// </summary>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding an open connection owned by the caller.</returns>
    /// <exception cref="Microsoft.Data.SqlClient.SqlException">SQL Server cannot be reached or authentication fails.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// await using var connection = await probe.OpenAsync(cancellationToken);
    /// </code>
    /// </example>
    public async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { Enlist = false };
        var connection = new SqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Checks that required tables exist and reads the Notifications component's version marker.
    /// </summary>
    /// <param name="connection">Open database connection used by the command.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the version number, or null if a table or marker is missing.</returns>
    /// <exception cref="Microsoft.Data.SqlClient.SqlException">The query cannot be executed.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// int? version = await probe.ReadVersionAsync(connection, cancellationToken);
    /// </code>
    /// </example>
    public async Task<int?> ReadVersionAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = """
            IF OBJECT_ID(N'notifications.SchemaVersions', N'U') IS NULL
                OR OBJECT_ID(N'notifications.OutboxMessages', N'U') IS NULL
                OR OBJECT_ID(N'notifications.__EFMigrationsHistory', N'U') IS NULL
                SELECT CAST(NULL AS int);
            ELSE
                SELECT [Version] FROM [notifications].[SchemaVersions] WHERE [Component] = @Component;
            """;
        command.Parameters.AddWithValue("@Component", NotificationsDbContext.SchemaComponent);
        var version = await command.ExecuteScalarAsync(cancellationToken);
        return version is int value ? value : null;
    }
}
