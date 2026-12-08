using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class ClaimedNotificationTests
{
    [Fact]
    public void Constructor_preserves_claim_metadata()
    {
        var envelope = NotificationEnvelope.Create(
            new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent("Claimed."),
                IdempotencyKey = "claimed"
            },
            new SourceSystem("UnitTests"),
            DateTimeOffset.UtcNow);
        var lockToken = Guid.NewGuid();
        var lockedUntil = DateTimeOffset.UtcNow.AddMinutes(2);

        var claimed = new ClaimedNotification(
            envelope,
            attemptCount: 1,
            lockToken,
            lockedUntil);

        Assert.Same(envelope, claimed.Envelope);
        Assert.Equal(1, claimed.AttemptCount);
        Assert.Equal(lockToken, claimed.LockToken);
        Assert.Equal(lockedUntil.ToUniversalTime(), claimed.LockedUntil);
    }

    [Fact]
    public void Constructor_rejects_a_non_positive_attempt_count()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ClaimedNotification(
                CreateEnvelope(),
                attemptCount: 0,
                Guid.NewGuid(),
                DateTimeOffset.UtcNow.AddMinutes(1)));
    }

    [Fact]
    public void Constructor_rejects_an_empty_lock_token()
    {
        Assert.Throws<ArgumentException>(() =>
            new ClaimedNotification(
                CreateEnvelope(),
                attemptCount: 1,
                Guid.Empty,
                DateTimeOffset.UtcNow.AddMinutes(1)));
    }

    [Fact]
    public void Constructor_rejects_a_default_lease_expiration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ClaimedNotification(
                CreateEnvelope(),
                attemptCount: 1,
                Guid.NewGuid(),
                default));
    }

    private static NotificationEnvelope CreateEnvelope()
    {
        return NotificationEnvelope.Create(
            new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent("Claimed."),
                IdempotencyKey = "claimed"
            },
            new SourceSystem("UnitTests"),
            DateTimeOffset.UtcNow);
    }
}
