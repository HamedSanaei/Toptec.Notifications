using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Executes trusted SQL migration scripts in sequential batches for integration tests.
/// </summary>
/// <remarks>
/// Supports standalone GO separators, not arbitrary sqlcmd directives or repeat counts.
/// </remarks>
internal static partial class SqlScriptRunner
{
    /// <summary>
    /// Provides the generated regex that recognizes standalone GO batch separators.
    /// </summary>
    /// <returns>The compiled regular expression used to split scripts.</returns>
    [GeneratedRegex(@"^\s*GO\s*(?:--.*)?$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex GoBatchSeparator();

    /// <summary>
    /// Splits a trusted SQL script into batches and executes each nonblank batch in order.
    /// </summary>
    /// <remarks>
    /// Uses a single open connection and a 60-second command timeout. Never execute scripts assembled from untrusted input.
    /// </remarks>
    /// <param name="connectionString">SQL Server connection string; do not expose credentials.</param>
    /// <param name="script">Trusted SQL script containing optional standalone GO batch separators.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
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
