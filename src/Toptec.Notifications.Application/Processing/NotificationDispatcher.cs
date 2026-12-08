using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Processing;

/// <summary>
/// Selects the single registered sender matching the envelope channel.
/// </summary>
/// <remarks>
/// Register at most one sender per channel. Missing sender produces a permanent failure; duplicate registrations are a configuration error.
/// </remarks>
/// <param name="senders">Available channel senders resolved from dependency injection.</param>
public sealed class NotificationDispatcher(IEnumerable<INotificationChannelSender> senders) : INotificationDispatcher
{
    /// <summary>
    /// Routes the envelope to the matching sender without modifying its state.
    /// </summary>
    /// <param name="notification">Validated notification envelope to dispatch.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the sender result or a permanent CHANNEL_NOT_CONFIGURED failure.</returns>
    /// <exception cref="InvalidOperationException">More than one sender matches the channel.</exception>
    /// <exception cref="OperationCanceledException">The sender honors caller cancellation.</exception>
    /// <example>
    /// <code>
    /// var outcome = await dispatcher.DispatchAsync(envelope, cancellationToken);
    /// </code>
    /// </example>
    public Task<NotificationDeliveryResult> DispatchAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
    {
        var sender = senders.SingleOrDefault(x => x.Channel == notification.Channel);
        return sender is null
            ? Task.FromResult(NotificationDeliveryResult.Failure(new("CHANNEL_NOT_CONFIGURED", NotificationErrorKind.Permanent)))
            : sender.SendAsync(notification, cancellationToken);
    }
}
