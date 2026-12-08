namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies a notification request within its source system and channel.
/// Comparison remains case-sensitive; surrounding whitespace is discarded.
/// </summary>
public sealed record IdempotencyKey
{
    public string Value { get; }

    public IdempotencyKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public override string ToString() => Value;
}
