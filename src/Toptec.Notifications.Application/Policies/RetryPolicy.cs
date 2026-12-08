using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Policies;

public sealed class RetryPolicy
{
    private readonly int _maxAttempts;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _maxDelay;

    public RetryPolicy(int maxAttempts, TimeSpan initialDelay, TimeSpan maxDelay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(initialDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDelay, initialDelay);
        _maxAttempts = maxAttempts;
        _initialDelay = initialDelay;
        _maxDelay = maxDelay;
    }

    public DateTimeOffset? NextAttempt(int attempt, NotificationErrorClassification error, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attempt, 1);
        ArgumentNullException.ThrowIfNull(error);
        if (error.Kind == NotificationErrorKind.Permanent || attempt >= _maxAttempts)
        {
            return null;
        }

        // Saturating integer arithmetic avoids floating-point rounding and overflow.
        var ticks = _initialDelay.Ticks;
        for (var index = 1; index < attempt && ticks < _maxDelay.Ticks; index++)
        {
            ticks = ticks > _maxDelay.Ticks / 2 ? _maxDelay.Ticks : ticks * 2;
        }

        var delay = TimeSpan.FromTicks(ticks);
        if (error.RetryAfter is { } retryAfter && retryAfter > delay)
        {
            delay = retryAfter;
        }

        now = now.ToUniversalTime();
        return delay > DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + delay;
    }
}