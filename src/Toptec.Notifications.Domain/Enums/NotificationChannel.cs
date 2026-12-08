namespace Toptec.Notifications.Domain.Enums;

/// <summary>
/// Defines stable logical destination identifiers persisted as numeric values.
/// </summary>
/// <remarks>
/// Only Telegram has a built-in sender. Do not reorder or reuse numeric values.
/// </remarks>
public enum NotificationChannel
{
    /// <summary>
    /// Telegram Bot API channel (built-in text sender available).
    /// </summary>
    Telegram = 1,
    /// <summary>
    /// SMS channel reserved for a future or custom sender.
    /// </summary>
    Sms = 2,
    /// <summary>
    /// Email channel reserved for a future or custom sender.
    /// </summary>
    Email = 3,
    /// <summary>
    /// Push notification channel reserved for a future or custom sender.
    /// </summary>
    Push = 4
}
