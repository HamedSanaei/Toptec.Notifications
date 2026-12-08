using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Infrastructure.Persistence.Entities;

/// <summary>
/// SQL Server representation of a notification waiting for delivery.
/// </summary>
public sealed class OutboxMessageEntity
{
    public Guid Id { get; set; }

    public string SourceSystem { get; set; } = string.Empty;

    public NotificationChannel Channel { get; set; }

    public string? Recipient { get; set; }

    public string Payload { get; set; } = string.Empty;

    public int PayloadVersion { get; set; }

    public string PayloadHash { get; set; } = string.Empty;

    public string IdempotencyKey { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }

    public NotificationOutboxStatus Status { get; set; }

    public int AttemptCount { get; set; }

    public DateTimeOffset? NextAttemptAt { get; set; }

    public DateTimeOffset? LockedUntil { get; set; }

    public Guid? LockToken { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public string? LastErrorCode { get; set; }

    public string? LastError { get; set; }

    public string? ProviderMessageId { get; set; }
}
