using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Persistence port for claiming Outbox messages and recording delivery outcomes.
/// Implementations must make claims atomic and fence updates with the claim token.
/// </summary>
public interface INotificationOutboxStore
{
    Task<IReadOnlyList<ClaimedNotification>> ClaimAsync(
        int batchSize,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<bool> MarkSentAsync(
        Guid notificationId,
        Guid lockToken,
        string? providerMessageId = null,
        CancellationToken cancellationToken = default);

    Task<bool> ScheduleRetryAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken = default);

    Task<bool> MoveToDeadLetterAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        CancellationToken cancellationToken = default);
}
