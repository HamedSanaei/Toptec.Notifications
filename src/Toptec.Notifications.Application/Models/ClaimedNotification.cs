using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Application.Models;

/// <summary>
/// A notification claimed by one processor for a bounded lease.
/// </summary>
public sealed record ClaimedNotification
{
    public NotificationEnvelope Envelope { get; }

    public int AttemptCount { get; }

    public Guid LockToken { get; }

    public DateTimeOffset LockedUntil { get; }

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
