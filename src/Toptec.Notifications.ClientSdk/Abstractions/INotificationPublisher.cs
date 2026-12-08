using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.ClientSdk.Abstractions;

/// <summary>
/// Defines the asynchronous persistence boundary used by a consuming application.
/// </summary>
/// <remarks>
/// Publish is not external delivery and does not participate in the caller's ambient business transaction. Use a stable key to resolve ambiguous outcomes.
/// </remarks>
public interface INotificationPublisher
{
    /// <summary>
    /// Queues a notification request in the outbox or identifies a previous equivalent request.
    /// </summary>
    /// <remarks>
    /// Invalid input may throw before I/O. Failed does not necessarily mean no row exists. Never use a fresh key for a retry of an ambiguous enqueue.
    /// </remarks>
    /// <param name="message">Notification request containing channel, content and idempotency metadata.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding Queued, AlreadyExists, IdempotencyConflict or Failed.</returns>
    /// <exception cref="ArgumentException">The request contains invalid values.</exception>
    /// <exception cref="OperationCanceledException">The caller cancels the operation.</exception>
    /// <example>
    /// <code>
    /// var result = await publisher.PublishAsync(message, cancellationToken);
    /// </code>
    /// </example>
    Task<NotificationPublishResult> PublishAsync(
        NotificationMessage message,
        CancellationToken cancellationToken = default);
}
