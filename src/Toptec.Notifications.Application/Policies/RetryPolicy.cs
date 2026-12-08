using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Policies;

public sealed class RetryPolicy(int maxAttempts, TimeSpan initialDelay, TimeSpan maxDelay)
{
    public DateTimeOffset? NextAttempt(int attempt, NotificationErrorClassification error, DateTimeOffset now)
    {
        if (error.Kind == NotificationErrorKind.Permanent || attempt >= maxAttempts)
        {
            return null;
        }

        var ticks = Math.Min(maxDelay.Ticks, initialDelay.Ticks * Math.Pow(2, Math.Max(0, attempt - 1)));
        var delay = TimeSpan.FromTicks((long)ticks);
        if (error.RetryAfter is { } retryAfter && retryAfter > delay)
        {
            delay = retryAfter;
        }

        return delay > DateTimeOffset.MaxValue - now ? DateTimeOffset.MaxValue : now + delay;
    }
}
