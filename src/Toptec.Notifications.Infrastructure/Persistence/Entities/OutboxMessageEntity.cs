using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Infrastructure.Persistence.Entities;

/// <summary>
/// Represents a persisted notification row and its delivery lifecycle state.
/// </summary>
/// <remarks>
/// This mutable EF Core entity is an infrastructure detail. Use the publisher and fenced store operations rather than directly modifying lifecycle fields. Payload and destination may contain sensitive data; restrict database access.
/// </remarks>
public sealed class OutboxMessageEntity
{
    /// <summary>
    /// Gets or sets the non-generated primary key for the notification.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the consumer identity (nvarchar(128)) used for source ownership and idempotency.
    /// </summary>
    public string SourceSystem { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the logical channel stored as a tinyint.
    /// </summary>
    public NotificationChannel Channel { get; set; }

    /// <summary>
    /// Gets or sets the optional explicit destination (nvarchar(512)).
    /// </summary>
    public string? Recipient { get; set; }

    /// <summary>
    /// Gets or sets the serialized JSON payload stored as nvarchar(max).
    /// </summary>
    /// <remarks>
    /// May contain sensitive notification content; do not log it.
    /// </remarks>
    public string Payload { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the positive payload contract version.
    /// </summary>
    public int PayloadVersion { get; set; }

    /// <summary>
    /// Gets or sets the uppercase hexadecimal SHA-256 hash of the UTF-8 payload (char(64)).
    /// </summary>
    /// <remarks>
    /// Detects accidental corruption and supports idempotency; not an authentication mechanism.
    /// </remarks>
    public string PayloadHash { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the case-sensitive business-event key (nvarchar(256)); unique within source and channel.
    /// </summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional trace identifier (nvarchar(128)).
    /// </summary>
    public string? CorrelationId { get; set; }

    /// <summary>
    /// Gets or sets the persisted lifecycle state.
    /// </summary>
    public NotificationOutboxStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the nonnegative count incremented by every claim, including recovered claims.
    /// </summary>
    public int AttemptCount { get; set; }

    /// <summary>
    /// Gets or sets the UTC eligibility timestamp for a retry; non-null only in RetryScheduled.
    /// </summary>
    public DateTimeOffset? NextAttemptAt { get; set; }

    /// <summary>
    /// Gets or sets the current UTC lease expiration; non-null only in Processing.
    /// </summary>
    public DateTimeOffset? LockedUntil { get; set; }

    /// <summary>
    /// Gets or sets the fencing token; non-null only in Processing and replaced on reclaim.
    /// </summary>
    public Guid? LockToken { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the original request.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the timestamp of the most recent lifecycle transition.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the optional timestamp of recorded delivery success.
    /// </summary>
    public DateTimeOffset? SentAt { get; set; }

    /// <summary>
    /// Gets or sets the optional machine-readable error code (nvarchar(128)).
    /// </summary>
    public string? LastErrorCode { get; set; }

    /// <summary>
    /// Gets or sets the reserved optional error-detail column (nvarchar(2048)).
    /// </summary>
    /// <remarks>
    /// Current delivery transitions clear this column rather than retaining potentially sensitive exception text.
    /// </remarks>
    public string? LastError { get; set; }

    /// <summary>
    /// Gets or sets the optional provider-assigned identifier (nvarchar(256)).
    /// </summary>
    public string? ProviderMessageId { get; set; }
}
