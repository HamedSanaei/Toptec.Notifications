using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Processing;

public sealed class NotificationDispatcher(IEnumerable<INotificationChannelSender> senders) : INotificationDispatcher
{
    public Task<NotificationDeliveryResult> DispatchAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
    {
        var sender = senders.SingleOrDefault(x => x.Channel == notification.Channel);
        return sender is null
            ? Task.FromResult(NotificationDeliveryResult.Failure(new("CHANNEL_NOT_CONFIGURED", NotificationErrorKind.Permanent)))
            : sender.SendAsync(notification, cancellationToken);
    }
}
