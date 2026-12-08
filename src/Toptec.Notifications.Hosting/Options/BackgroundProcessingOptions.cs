namespace Toptec.Notifications.Hosting.Options;

public sealed class BackgroundProcessingOptions
{
    public bool Enabled { get; set; } = true;
    public int BatchSize { get; set; } = 20;
    public int MaxConcurrency { get; set; } = 2;
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(2);
    public RetryOptions Retry { get; } = new();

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

public sealed class RetryOptions
{
    public int MaxAttempts { get; set; } = 8;
    public TimeSpan InitialDelay { get; set; } = TimeSpan.FromSeconds(30);
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromMinutes(30);
}
