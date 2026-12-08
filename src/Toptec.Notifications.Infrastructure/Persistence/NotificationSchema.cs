namespace Toptec.Notifications.Infrastructure.Persistence;

/// <summary>
/// Defines the SQL schema contract shared by versioned migrations and runtime probes.
/// </summary>
/// <remarks>
/// Schema changes require a new reviewed SQL migration. The runtime never creates or upgrades tables.
/// </remarks>
public static class NotificationSchema
{
    /// <summary>The fixed logical component name stored in SchemaVersions.</summary>
    public const string Component = "Toptec.Notifications";

    /// <summary>The logical schema version required by the current runtime.</summary>
    public const int CurrentVersion = 1;
}
