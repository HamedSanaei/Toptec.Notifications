using Microsoft.Data.SqlClient;

namespace Toptec.Notifications.Infrastructure.Persistence;

public sealed class NotificationSchemaProbe(string connectionString)
{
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
