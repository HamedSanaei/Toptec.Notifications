namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies the wider operation associated with a notification.
/// </summary>
/// <remarks>
/// Trimmed, case-sensitive, nonblank value. Do not store sensitive business data or credentials in correlation identifiers; the publisher imposes a 128-character limit.
/// </remarks>
/// <example>
/// <code>
/// new CorrelationId("request-42")
/// </code>
/// </example>
public sealed record CorrelationId
{
    /// <summary>
    /// Gets the normalized, nonblank operation correlation identifier.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a operation correlation identifier by trimming surrounding whitespace.
    /// </summary>
    /// <remarks>
    /// Comparison preserves case. Storage-specific maximum lengths are enforced by the publisher.
    /// </remarks>
    /// <param name="value">Nonblank operation correlation identifier to normalize.</param>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty or whitespace.</exception>
    public CorrelationId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    /// <summary>
    /// Returns the normalized operation correlation identifier.
    /// </summary>
    /// <returns>The underlying string value.</returns>
    public override string ToString() => Value;
}
