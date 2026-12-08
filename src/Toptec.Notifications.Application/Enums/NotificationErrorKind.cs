namespace Toptec.Notifications.Application.Enums;

/// <summary>
/// Distinguishes temporary failures from permanent delivery failures.
/// </summary>
public enum NotificationErrorKind
{
    /// <summary>
    /// The operation may succeed when retried.
    /// </summary>
    Transient = 1,
    /// <summary>
    /// Retrying the same request is not expected to succeed.
    /// </summary>
    Permanent = 2
}
