namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Optional identifier used to correlate a notification with a wider operation.
/// </summary>
public sealed record CorrelationId
{
    public string Value { get; }

    public CorrelationId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim();
    }

    public override string ToString() => Value;
}
