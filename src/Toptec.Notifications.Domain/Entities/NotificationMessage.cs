using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Describes a notification request submitted by a consumer.
/// Source system and payload version are assigned when an envelope is created.
/// </summary>
public sealed record NotificationMessage
{
    public NotificationChannel Channel { get; init; }

    public required NotificationContent Content { get; init; }

    public required string IdempotencyKey { get; init; }

    public string? Recipient { get; init; }

    public string? CorrelationId { get; init; }
}
