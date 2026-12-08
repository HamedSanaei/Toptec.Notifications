namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies the persisted content schema version.
/// </summary>
/// <remarks>
/// A positive version is valid as a value object even if the current serializer cannot handle it.
/// </remarks>
public sealed record PayloadVersion
{
    /// <summary>
    /// The numeric version written for new payloads; currently 1.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// Gets the positive version number.
    /// </summary>
    public int Value { get; }

    /// <summary>
    /// Gets the version object used when creating new envelopes.
    /// </summary>
    public static PayloadVersion Current { get; } = new(CurrentVersion);

    /// <summary>
    /// Creates a version value without checking serializer support.
    /// </summary>
    /// <param name="value">Positive schema version number.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
    /// <example>
    /// <code>
    /// var version = new PayloadVersion(1);
    /// </code>
    /// </example>
    public PayloadVersion(int value)
    {
        if (value <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "Payload version must be greater than zero.");
        }

        Value = value;
    }
}
