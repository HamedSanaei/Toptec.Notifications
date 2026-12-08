namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies an explicit destination for a notification.
/// The value is intentionally channel-agnostic.
/// </summary>
public sealed record Recipient
{
    public string Value { get; }

    public Recipient(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public override string ToString() => Value;
}
