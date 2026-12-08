using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Application.Policies;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class RetryPolicyTests
{
    private readonly RetryPolicy _policy = new(8, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(30));

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(7, 1800)]
    public void Exponential_delay_is_capped(int attempt, int seconds)
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddSeconds(seconds), _policy.NextAttempt(attempt, new("TEMP", NotificationErrorKind.Transient), now));
    }

    [Fact]
    public void Provider_retry_after_can_exceed_local_cap()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Equal(now.AddHours(1), _policy.NextAttempt(2, new("RATE_LIMIT", NotificationErrorKind.Transient, TimeSpan.FromHours(1)), now));
    }

    [Fact]
    public void Permanent_and_exhausted_attempts_are_not_retried()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.Null(_policy.NextAttempt(1, new("PERM", NotificationErrorKind.Permanent), now));
        Assert.Null(_policy.NextAttempt(8, new("TEMP", NotificationErrorKind.Transient), now));
    }
}
