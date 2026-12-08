using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Provider contract implemented by each supported notification channel.
/// </summary>
public interface INotificationChannelSender
{
    NotificationChannel Channel { get; }

    Task<NotificationDeliveryResult> SendAsync(
        NotificationEnvelope notification,
        CancellationToken cancellationToken = default);
}
