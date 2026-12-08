namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies an explicit channel-independent destination.
/// </summary>
/// <remarks>
/// The provider interprets the value; the publisher imposes a 512-character limit. Null on the message means no explicit destination.
/// </remarks>
/// <example>
/// <code>
/// new Recipient("-1001234567890")
/// </code>
/// </example>
public sealed record Recipient
{
    /// <summary>
    /// Gets the normalized, nonblank channel-independent destination.
    /// </summary>
    public string Value { get; }

    /// <summary>
    /// Creates a channel-independent destination by trimming surrounding whitespace.
    /// </summary>
    /// <remarks>
    /// Comparison preserves case. Storage-specific maximum lengths are enforced by the publisher.
    /// </remarks>
    /// <param name="value">Nonblank channel-independent destination to normalize.</param>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">The value is empty or whitespace.</exception>
    public Recipient(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    /// <summary>
    /// Returns the normalized channel-independent destination.
    /// </summary>
    /// <returns>The underlying string value.</returns>
    public override string ToString() => Value;
}
