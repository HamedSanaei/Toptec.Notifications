namespace Toptec.Notifications.ClientSdk.Models;

/// <summary>
/// Configures the source identity, SQL connection and enqueue time budget.
/// </summary>
/// <remarks>
/// Set during registration and do not mutate at runtime. Store connection credentials in host configuration or secret storage.
/// </remarks>
/// <example>
/// <code>
/// var options = new NotificationsOptions { SourceSystem = "InsuranceAI", ConnectionString = connectionString };
/// </code>
/// </example>
public sealed class NotificationsOptions
{
    /// <summary>
    /// Gets or sets the stable source name; required, trimmed and limited to 128 characters.
    /// </summary>
    /// <remarks>
    /// Replicas of the same consumer must use exactly the same name; separate consumers need distinct names under database collation.
    /// </remarks>
    public string SourceSystem { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the SQL Server connection string used by the publisher and worker.
    /// </summary>
    /// <remarks>
    /// Use a secret store and least-privilege database credentials. Publisher connections disable ambient transaction enlistment.
    /// </remarks>
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Gets the mutable enqueue options to configure before registration is complete.
    /// </summary>
    public EnqueueOptions Enqueue { get; } = new();

    /// <summary>
    /// Checks and normalizes local settings without connecting to SQL Server.
    /// </summary>
    /// <exception cref="ArgumentException">Required settings or the connection string are invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Source length or enqueue timeout is outside the permitted range.</exception>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(SourceSystem);
        ArgumentException.ThrowIfNullOrWhiteSpace(ConnectionString);

        SourceSystem = SourceSystem.Trim();

        if (SourceSystem.Length > 128)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SourceSystem),
                "SourceSystem cannot exceed 128 characters.");
        }

        _ = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(ConnectionString);

        if (Enqueue.Timeout <= TimeSpan.Zero
            || Enqueue.Timeout.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Enqueue.Timeout),
                "Outbox enqueue timeout must be positive and fit in an Int32 number of milliseconds.");
        }
    }
}

/// <summary>
/// Controls the publisher's overall asynchronous SQL I/O budget.
/// </summary>
public sealed class EnqueueOptions
{
    /// <summary>
    /// Gets or sets the positive enqueue timeout; defaults to five seconds.
    /// </summary>
    /// <remarks>
    /// Applies to connection opening, insert and duplicate lookup together. Must fit Int32 milliseconds. Cancellation is cooperative, not a hard real-time deadline.
    /// </remarks>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
}
