namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies the consumer application that created a notification.
/// </summary>
public sealed record SourceSystem
{
    public string Value { get; }

    public SourceSystem(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public override string ToString() => Value;
}
