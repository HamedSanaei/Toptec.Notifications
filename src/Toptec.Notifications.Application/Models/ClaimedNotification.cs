using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Models;

/// <summary>
/// Associates a persisted envelope with its current delivery attempt and exclusive lease token.
/// </summary>
/// <remarks>
/// A claim is temporary, not a guarantee of exactly-once delivery. Use the same token when updating state and discard it after expiry.
/// </remarks>
public sealed record ClaimedNotification
{
    /// <summary>
    /// Gets the validated notification to dispatch.
    /// </summary>
    public NotificationEnvelope Envelope { get; }

    /// <summary>
    /// Gets the positive attempt number, including this claim and previous recovered claims.
    /// </summary>
    public int AttemptCount { get; }

    /// <summary>
    /// Gets the nonempty fencing token for the current claim.
    /// </summary>
    public Guid LockToken { get; }

    /// <summary>
    /// Gets the expiration of the claim as a UTC timestamp.
    /// </summary>
    public DateTimeOffset LockedUntil { get; }

    /// <summary>
    /// Creates a validated representation of a claimed message.
    /// </summary>
    /// <remarks>
    /// The constructor normalizes the lease timestamp but does not check it against the current clock.
    /// </remarks>
    /// <param name="envelope">Persisted validated envelope.</param>
    /// <param name="attemptCount">Positive attempt number including this claim.</param>
    /// <param name="lockToken">Nonempty ownership token.</param>
    /// <param name="lockedUntil">Nondefault lease expiration.</param>
    /// <exception cref="ArgumentNullException">The envelope is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The attempt count or expiration is invalid.</exception>
    /// <exception cref="ArgumentException">The token is empty.</exception>
    /// <example>
    /// <code>
    /// var claim = new ClaimedNotification(envelope, 1, Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(2));
    /// </code>
    /// </example>
    public ClaimedNotification(
        NotificationEnvelope envelope,
        int attemptCount,
        Guid lockToken,
        DateTimeOffset lockedUntil)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (attemptCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(attemptCount));
        }

        if (lockToken == Guid.Empty)
        {
            throw new ArgumentException("Lock token cannot be empty.", nameof(lockToken));
        }

        if (lockedUntil == default)
        {
            throw new ArgumentOutOfRangeException(nameof(lockedUntil));
        }

        Envelope = envelope;
        AttemptCount = attemptCount;
        LockToken = lockToken;
        LockedUntil = lockedUntil.ToUniversalTime();
    }
}
