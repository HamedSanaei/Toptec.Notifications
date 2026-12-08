namespace Toptec.Notifications.Application.Enums;

/// <summary>
/// Persisted lifecycle states of an Outbox notification.
/// Numeric values are part of the database contract and must remain stable.
/// </summary>
public enum NotificationOutboxStatus : byte
{
    Pending = 1,
    Processing = 2,
    RetryScheduled = 3,
    Sent = 4,
    DeadLetter = 5
}
