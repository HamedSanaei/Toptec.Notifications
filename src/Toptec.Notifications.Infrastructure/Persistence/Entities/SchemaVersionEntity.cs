namespace Toptec.Notifications.Infrastructure.Persistence.Entities;

/// <summary>
/// Tracks the logical database schema version supported by Notifications.
/// </summary>
public sealed class SchemaVersionEntity
{
    public string Component { get; set; } = string.Empty;

    public int Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
