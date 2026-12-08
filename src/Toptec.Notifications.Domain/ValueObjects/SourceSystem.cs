namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies the consuming application that owns the notification.
/// </summary>
/// <remarks>
/// Use a stable name, identical across replicas. The publisher limits the name to 128 characters. Avoid names that differ only by database collation equivalence.
/// </remarks>
/// <example>
/// <code>
/// new SourceSystem("InsuranceAI")
/// </code>
/// </example>
public sealed record SourceSystem
{
    /// <summary>
    /// Gets the normalized, nonblank consumer application identity.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a consumer application identity by trimming surrounding whitespace.
    /// </summary>
    /// <remarks>
    /// Comparison preserves case. Storage-specific maximum lengths are enforced by the publisher.
    /// </remarks>
    /// <param name="value">Nonblank consumer application identity to normalize.</param>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty or whitespace.</exception>
    public SourceSystem(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    /// <summary>
    /// Returns the normalized consumer application identity.
    /// </summary>
    /// <returns>The underlying string value.</returns>
    public override string ToString() => Value;
}
