namespace Toptec.Notifications.Hosting.Options;

/// <summary>
/// Configures the in-process polling worker, concurrency, leases and retry policy.
/// </summary>
/// <remarks>
/// Configure once at registration. Invalid settings disable the worker without stopping the host. A lease must exceed the Telegram request timeout plus a one-second margin.
/// </remarks>
/// <example>
/// <code>
/// builder.AddBackgroundProcessing(o =&gt; { o.BatchSize = 20; o.MaxConcurrency = 2; });
/// </code>
/// </example>
public sealed class BackgroundProcessingOptions
{
    /// <summary>
    /// Gets or sets whether the worker runs; defaults to true.
    /// </summary>
    /// <remarks>
    /// When false, no schema probe or outbox polling occurs.
    /// </remarks>
    public bool Enabled { get; set; } = true;
    /// <summary>
    /// Gets or sets the maximum claim work per polling cycle; defaults to 20 and must be between 1 and 1000.
    /// </summary>
    public int BatchSize { get; set; } = 20;
    /// <summary>
    /// Gets or sets the maximum simultaneous deliveries; defaults to 2 and must be between 1 and BatchSize.
    /// </summary>
    /// <remarks>
    /// Each delivery has its own dependency injection scope and database context.
    /// </remarks>
    public int MaxConcurrency { get; set; } = 2;
    /// <summary>
    /// Gets or sets the delay between processing cycles; defaults to five seconds.
    /// </summary>
    /// <remarks>
    /// Must be positive and fit Int32 milliseconds.
    /// </remarks>
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    /// <summary>
    /// Gets or sets the claim ownership duration; defaults to two minutes.
    /// </summary>
    /// <remarks>
    /// Must exceed one second and fit Int32 milliseconds. Allow enough time for provider I/O and final persistence.
    /// </remarks>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
    /// <summary>
    /// Gets the retry settings to configure before starting the host.
    /// </summary>
    public RetryOptions Retry { get; } = new();

    /// <summary>
    /// Checks batch, concurrency, timing and retry bounds before any database connection.
    /// </summary>
    /// <exception cref="ArgumentException">One or more processing settings are invalid.</exception>
    internal void Validate()
    {
        var maximum = TimeSpan.FromMilliseconds(int.MaxValue);
        if (BatchSize is < 1 or > 1000 || MaxConcurrency < 1 || MaxConcurrency > BatchSize
            || PollingInterval <= TimeSpan.Zero || PollingInterval > maximum
            || LeaseDuration <= TimeSpan.FromSeconds(1) || LeaseDuration > maximum
            || Retry.MaxAttempts < 1 || Retry.InitialDelay <= TimeSpan.Zero
            || Retry.MaxDelay < Retry.InitialDelay || Retry.MaxDelay > TimeSpan.FromDays(365))
        {
            throw new ArgumentException("Invalid notification processing configuration.");
        }
    }
}

/// <summary>
/// Configures how the worker retries transient delivery failures.
/// </summary>
/// <remarks>
/// Provider RetryAfter may exceed the local maximum delay; permanent failures are not retried.
/// </remarks>
/// <example>
/// <code>
/// builder.AddBackgroundProcessing(o =&gt; { o.Retry.MaxAttempts = 8; o.Retry.InitialDelay = TimeSpan.FromSeconds(30); });
/// </code>
/// </example>
public sealed class RetryOptions
{
    /// <summary>
    /// Gets or sets the maximum claim attempts, including the first; defaults to 8 and must be positive.
    /// </summary>
    public int MaxAttempts { get; set; } = 8;
    /// <summary>
    /// Gets or sets the positive initial retry delay; defaults to 30 seconds.
    /// </summary>
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>
    /// Gets or sets the local exponential backoff cap; defaults to 30 minutes.
    /// </summary>
    /// <remarks>
    /// Must be at least InitialDelay and no greater than 365 days.
    /// </remarks>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(30);
}
