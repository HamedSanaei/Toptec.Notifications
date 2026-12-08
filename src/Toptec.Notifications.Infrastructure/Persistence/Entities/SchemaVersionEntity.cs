namespace Toptec.Notifications.Infrastructure.Persistence.Entities;

/// <summary>
/// Stores the logical schema compatibility marker for a component.
/// </summary>
public sealed class SchemaVersionEntity
{
    /// <summary>
    /// Gets or sets the unique component identifier.
    /// </summary>
    public string Component { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the logical schema version expected by the worker.
    /// </summary>
    public int Version { get; set; }

    /// <summary>
    /// Gets or sets the timestamp at which the marker was updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
