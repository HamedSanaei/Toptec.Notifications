using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.ClientSdk.Abstractions;

/// <summary>
/// Publishes a notification request to the consumer database Outbox.
/// </summary>
public interface INotificationPublisher
{
    Task<NotificationPublishResult> PublishAsync(
        NotificationMessage message,
        CancellationToken cancellationToken = default);
}
