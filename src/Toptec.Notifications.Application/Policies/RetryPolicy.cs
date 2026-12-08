using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Policies;

/// <summary>
/// Calculates the next eligible delivery time using bounded exponential backoff.
/// </summary>
/// <remarks>
/// A permanent failure or exhausted attempt limit is terminal. A positive provider RetryAfter can exceed the local delay cap. Integer arithmetic saturates rather than overflowing.
/// </remarks>
public sealed class RetryPolicy
{
    private readonly int _maxAttempts;
    private readonly TimeSpan _initialDelay;
    private readonly TimeSpan _maxDelay;

    /// <summary>
    /// Configures the retry limit and local exponential-backoff bounds.
    /// </summary>
    /// <param name="maxAttempts">Maximum number of delivery attempts including the first.</param>
    /// <param name="initialDelay">Positive delay after the first failed attempt.</param>
    /// <param name="maxDelay">Local cap at least as large as the initial delay.</param>
    /// <exception cref="ArgumentOutOfRangeException">An attempt limit or delay is invalid.</exception>
    public RetryPolicy(int maxAttempts, TimeSpan initialDelay, TimeSpan maxDelay)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(initialDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDelay, initialDelay);
        _maxAttempts = maxAttempts;
        _initialDelay = initialDelay;
        _maxDelay = maxDelay;
    }

    /// <summary>
    /// Calculates the next retry timestamp or determines that a failure is terminal.
    /// </summary>
    /// <remarks>
    /// Delay doubles per attempt up to the configured cap; the provider delay wins if greater. The result is UTC and saturates at DateTimeOffset.MaxValue.
    /// </remarks>
    /// <param name="attempt">Current positive attempt number.</param>
    /// <param name="error">Classified failure with optional RetryAfter.</param>
    /// <param name="now">Reference timestamp for the calculation.</param>
    /// <returns>The next eligible UTC timestamp, or null for permanent or exhausted failures.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The attempt is not positive.</exception>
    /// <exception cref="ArgumentNullException">The error is null.</exception>
    /// <example>
    /// <code>
    /// var next = new RetryPolicy(8, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(30)).NextAttempt(1, error, DateTimeOffset.UtcNow);
    /// </code>
    /// </example>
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
