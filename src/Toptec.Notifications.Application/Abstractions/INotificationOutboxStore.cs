using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Defines atomic claims and fenced delivery-state transitions.
/// </summary>
/// <remarks>
/// Implementations must increment the attempt count and issue a new token per claim. Finalization must require current ownership and an active lease; external delivery is at-least-once.
/// </remarks>
public interface INotificationOutboxStore
{
    /// <summary>
    /// Claims eligible pending, due-retry or expired-processing messages atomically.
    /// </summary>
    /// <remarks>
    /// Claim only what can be processed immediately. No external provider call belongs in the claim transaction.
    /// </remarks>
    /// <param name="batchSize">Maximum number of messages to claim in this operation.</param>
    /// <param name="leaseDuration">Positive claim duration used to calculate the expiration.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the successfully claimed and validated messages; an empty list means no valid messages were returned.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The batch size or lease is outside the supported range.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// var claimed = await store.ClaimAsync(2, TimeSpan.FromMinutes(2), cancellationToken);
    /// </code>
    /// </example>
    Task<IReadOnlyList<ClaimedNotification>> ClaimAsync(
        int batchSize,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a successful delivery and releases the current claim.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="providerMessageId">Optional nonblank provider-assigned message identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true if the owned, unexpired claim was updated; false if ownership was lost.</returns>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.MarkSentAsync(claim.Envelope.Id, claim.LockToken, "42", cancellationToken);
    /// </code>
    /// </example>
    Task<bool> MarkSentAsync(
        Guid notificationId,
        Guid lockToken,
        string? providerMessageId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Schedules the next attempt after a transient failure and releases the claim.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <param name="nextAttemptAt">Nondefault time at which the message becomes eligible for retry.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true if the owned, unexpired claim was updated; otherwise false.</returns>
    /// <exception cref="ArgumentException">The failure is not transient or metadata is invalid.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.ScheduleRetryAsync(claim.Envelope.Id, claim.LockToken, error, DateTimeOffset.UtcNow.AddMinutes(1), cancellationToken);
    /// </code>
    /// </example>
    Task<bool> ScheduleRetryAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a terminal delivery failure and releases the current claim.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true if the owned, unexpired claim was updated; otherwise false.</returns>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.MoveToDeadLetterAsync(claim.Envelope.Id, claim.LockToken, error, cancellationToken);
    /// </code>
    /// </example>
    Task<bool> MoveToDeadLetterAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        CancellationToken cancellationToken = default);
}
