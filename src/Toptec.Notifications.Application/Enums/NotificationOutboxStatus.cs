namespace Toptec.Notifications.Application.Enums;

/// <summary>
/// Defines persisted lifecycle states; numeric values are part of the SQL contract.
/// </summary>
/// <remarks>
/// Do not reorder or reuse values. Only Processing carries an active claim; only RetryScheduled carries a next attempt time.
/// </remarks>
public enum NotificationOutboxStatus : byte
{
    /// <summary>
    /// Queued and eligible for an initial claim.
    /// </summary>
    Pending = 1,
    /// <summary>
    /// Claimed with a token and lease; an expired lease can be reclaimed.
    /// </summary>
    Processing = 2,
    /// <summary>
    /// Transient failure with a scheduled next attempt.
    /// </summary>
    RetryScheduled = 3,
    /// <summary>
    /// Provider acknowledged delivery and the result was recorded.
    /// </summary>
    Sent = 4,
    /// <summary>
    /// Terminal failure requiring operational review or explicit remediation.
    /// </summary>
    DeadLetter = 5
}
