using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Toptec.Notifications.IntegrationTests;

internal static partial class SqlScriptRunner
{
    [GeneratedRegex(@"^\s*GO\s*(?:--.*)?$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex GoBatchSeparator();

    public static async Task ExecuteAsync(
        string connectionString,
        string script,
        CancellationToken cancellationToken = default)
    {
        var batches = GoBatchSeparator().Split(script);

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        foreach (var batch in batches.Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 60;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
