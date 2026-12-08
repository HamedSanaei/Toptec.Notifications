namespace Toptec.Notifications.ClientSdk.Models;

/// <summary>
/// Configuration required by the public notification publisher.
/// </summary>
public sealed class NotificationsOptions
{
    public string SourceSystem { get; set; } = string.Empty;

    public string ConnectionString { get; set; } = string.Empty;

    public EnqueueOptions Enqueue { get; } = new();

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
/// Time budget for the complete asynchronous Outbox write boundary.
/// </summary>
public sealed class EnqueueOptions
{
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
}
