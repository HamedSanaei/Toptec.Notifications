using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Routes a persisted envelope to its configured channel sender.
/// </summary>
/// <remarks>
/// Dispatch is not responsible for claim ownership, retry scheduling or database updates.
/// </remarks>
public interface INotificationDispatcher
{
    /// <summary>
    /// Selects the channel sender and attempts one delivery.
    /// </summary>
    /// <param name="notification">Validated notification envelope to dispatch.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the delivery result or a permanent CHANNEL_NOT_CONFIGURED failure when no sender is registered.</returns>
    /// <exception cref="OperationCanceledException">The caller cancels the operation.</exception>
    Task<NotificationDeliveryResult> DispatchAsync(
        NotificationEnvelope notification,
        CancellationToken cancellationToken = default);
}
