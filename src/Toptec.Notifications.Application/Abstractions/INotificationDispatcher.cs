using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Dispatches a persisted notification envelope to the sender registered for its channel.
/// </summary>
public interface INotificationDispatcher
{
    Task<NotificationDeliveryResult> DispatchAsync(
        NotificationEnvelope notification,
        CancellationToken cancellationToken = default);
}
