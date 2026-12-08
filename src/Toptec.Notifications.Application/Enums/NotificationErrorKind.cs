namespace Toptec.Notifications.Application.Enums;

/// <summary>
/// Indicates whether a delivery failure may succeed when retried.
/// </summary>
public enum NotificationErrorKind
{
    Transient = 1,
    Permanent = 2
}
