namespace Toptec.Notifications.Domain.Enums;

/// <summary>
/// Describes the outcome of persisting a notification request.
/// </summary>
public enum NotificationPublishStatus
{
    Queued = 1,
    AlreadyExists = 2,
    Failed = 3,
    IdempotencyConflict = 4
}
