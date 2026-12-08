namespace Toptec.Notifications.Domain.Enums;

/// <summary>
/// Defines stable outcomes of an outbox enqueue operation.
/// </summary>
public enum NotificationPublishStatus
{
    /// <summary>
    /// A new request was written to the outbox.
    /// </summary>
    Queued = 1,
    /// <summary>
    /// The same source, channel, key and serialized payload already exist.
    /// </summary>
    AlreadyExists = 2,
    /// <summary>
    /// The enqueue operation failed or persistence could not be confirmed.
    /// </summary>
    Failed = 3,
    /// <summary>
    /// The same idempotency scope and key were used with a different payload.
    /// </summary>
    IdempotencyConflict = 4
}
