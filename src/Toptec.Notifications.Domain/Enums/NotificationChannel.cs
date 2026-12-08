namespace Toptec.Notifications.Domain.Enums;

/// <summary>
/// Identifies the logical destination channel of a notification.
/// </summary>
public enum NotificationChannel
{
    Telegram = 1,
    Sms = 2,
    Email = 3,
    Push = 4
}
