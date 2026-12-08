namespace Toptec.Notifications.Domain.ValueObjects;

/// <summary>
/// Identifies the schema version used to represent notification content.
/// </summary>
public readonly record struct PayloadVersion
{
    public const int CurrentVersion = 1;

    public int Value { get; }

    public static PayloadVersion Current { get; } = new(CurrentVersion);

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
