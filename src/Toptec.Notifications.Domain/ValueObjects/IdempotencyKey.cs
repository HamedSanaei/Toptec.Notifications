namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies a business event within its source and channel.
/// </summary>
/// <remarks>
/// Surrounding whitespace is trimmed and comparison is case-sensitive. The publisher imposes a 256-character limit. Reuse for retries, not distinct events.
/// </remarks>
/// <example>
/// <code>
/// new IdempotencyKey("sale:123:created")
/// </code>
/// </example>
public sealed record IdempotencyKey
{
    /// <summary>
    /// Gets the normalized, nonblank case-sensitive business-event key.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a case-sensitive business-event key by trimming surrounding whitespace.
    /// </summary>
    /// <remarks>
    /// Comparison preserves case. Storage-specific maximum lengths are enforced by the publisher.
    /// </remarks>
    /// <param name="value">Nonblank case-sensitive business-event key to normalize.</param>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty or whitespace.</exception>
    public IdempotencyKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    /// <summary>
    /// Returns the normalized case-sensitive business-event key.
    /// </summary>
    /// <returns>The underlying string value.</returns>
    public override string ToString() => Value;
}
