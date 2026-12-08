using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Application.Policies;
using Xunit;

namespace Toptec.Notifications.UnitTests;

/// <summary>
/// Verifies bounded exponential backoff, provider retry delay, attempt exhaustion and overflow protection.
/// </summary>
public sealed class RetryPolicyTests
{
    private readonly RetryPolicy _policy = new(8, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(30));

    /// <summary>
    /// Verifies that exponential delay is capped.
    /// </summary>
    /// <param name="attempt">Attempt number used by the theory case.</param>
    /// <param name="seconds">Expected delay in seconds after applying the local cap.</param>
    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(7, 1800)]
    public void Exponential_delay_is_capped(int attempt, int seconds)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddSeconds(seconds), _policy.NextAttempt(attempt, new("TEMP", NotificationErrorKind.Transient), now));
    }

    /// <summary>
    /// Verifies that provider retry after can exceed local cap.
    /// </summary>
    [Fact]
    public void Provider_retry_after_can_exceed_local_cap()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddHours(1), _policy.NextAttempt(2, new("RATE_LIMIT", NotificationErrorKind.Transient, TimeSpan.FromHours(1)), now));
    }

    /// <summary>
    /// Verifies that retry policy saturates without overflow for large values.
    /// </summary>
    [Fact]
    public void Retry_policy_saturates_without_overflow_for_large_values()
    {
        var policy = new RetryPolicy(int.MaxValue, TimeSpan.FromTicks(1), TimeSpan.MaxValue);
        Assert.Equal(DateTimeOffset.MaxValue, policy.NextAttempt(int.MaxValue - 1,
            new("TEMP", NotificationErrorKind.Transient), DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Verifies that retry policy rejects invalid configuration and attempt.
    /// </summary>
    [Fact]
    public void Retry_policy_rejects_invalid_configuration_and_attempt()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy(0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy(2, TimeSpan.Zero, TimeSpan.FromSeconds(2)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RetryPolicy(2, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _policy.NextAttempt(0, new("TEMP", NotificationErrorKind.Transient), DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// Verifies that permanent and exhausted attempts are not retried.
    /// </summary>
    [Fact]
    public void Permanent_and_exhausted_attempts_are_not_retried()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Null(_policy.NextAttempt(1, new("PERM", NotificationErrorKind.Permanent), now));
        Assert.Null(_policy.NextAttempt(8, new("TEMP", NotificationErrorKind.Transient), now));
    }
}
