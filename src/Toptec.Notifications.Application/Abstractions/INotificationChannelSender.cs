using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Defines the provider boundary for a single logical notification channel.
/// </summary>
/// <remarks>
/// Implementations should honor cancellation, return safe classified failures and avoid internal retries that duplicate the application's retry policy.
/// </remarks>
public interface INotificationChannelSender
{
    /// <summary>
    /// Gets the single logical channel supported by this sender.
    /// </summary>
    NotificationChannel Channel { get; }

    /// <summary>
    /// Attempts one delivery to the configured provider.
    /// </summary>
    /// <param name="notification">Validated notification envelope to dispatch.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding a provider-independent delivery outcome.</returns>
    /// <exception cref="OperationCanceledException">The caller cancels the operation.</exception>
    Task<NotificationDeliveryResult> SendAsync(
        NotificationEnvelope notification,
        CancellationToken cancellationToken = default);
}
