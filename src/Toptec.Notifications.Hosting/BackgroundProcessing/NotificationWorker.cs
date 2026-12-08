using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Application.Policies;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.Hosting.Options;
using Toptec.Notifications.Infrastructure.Persistence;
using Toptec.Notifications.Infrastructure.Telegram;

namespace Toptec.Notifications.Hosting.BackgroundProcessing;

/// <summary>
/// Runs the source-scoped outbox polling and delivery loop inside the consuming host.
/// </summary>
/// <remarks>
/// Probes the schema without migrating, isolates startup and processing failures, and uses separate scopes for concurrent deliveries. Delivery is at-least-once; process failure after external acknowledgement can cause duplicate delivery.
/// </remarks>
/// <param name="scopes">Factory for independent claim and delivery scopes.</param>
/// <param name="sdk">Publisher configuration used for source identity and schema probe.</param>
/// <param name="options">Worker polling, concurrency, lease and retry configuration.</param>
/// <param name="logger">Optional structured logger.</param>
internal sealed class NotificationWorker(
    IServiceScopeFactory scopes,
    NotificationsOptions sdk,
    BackgroundProcessingOptions options,
    ILogger<NotificationWorker>? logger = null) : BackgroundService
{
    private readonly ILogger<NotificationWorker> _log = logger ?? NullLogger<NotificationWorker>.Instance;

    /// <summary>
    /// Validates settings, probes SQL Server and processes eligible messages until shutdown.
    /// </summary>
    /// <remarks>
    /// Disabled or incompatible configuration exits without stopping the host. SQL errors are retried except missing schema or columns; unexpected worker errors stop the worker and are logged without raw exception messages.
    /// </remarks>
    /// <param name="stoppingToken">Host shutdown token used to stop processing cooperatively.</param>
    /// <returns>A task representing the lifetime of the processing loop.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            _log.LogInformation(new EventId(1000, "NotificationsStartupStarted"), "Notifications startup started for {SourceSystem}; version {ProductVersion}.", sdk.SourceSystem, typeof(NotificationWorker).Assembly.GetName().Version);
            if (!options.Enabled)
            {
                return;
            }

            options.Validate();
            using (var scope = scopes.CreateScope())
            {
                if (scope.ServiceProvider.GetService<TelegramOptions>() is { } telegram)
                {
                    TelegramOptionsValidator.Validate(telegram);
                    if (telegram.RequestTimeout >= options.LeaseDuration - TimeSpan.FromSeconds(1))
                    {
                        throw new ArgumentException("Telegram timeout must be shorter than the claim lease.");
                    }
                }
            }

            _log.LogInformation(new EventId(1001, "NotificationsConfigurationValidated"), "Notifications configuration validated.");
            var probe = new NotificationSchemaProbe(sdk.ConnectionString);
            var ready = false;
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!ready)
                    {
                        var stopwatch = Stopwatch.StartNew();
                        _log.LogInformation(new EventId(1100, "DatabaseConnectivityCheckStarted"), "Checking notifications database.");
                        await using var connection = await probe.OpenAsync(stoppingToken);
                        _log.LogInformation(new EventId(1101, "DatabaseConnectivityCheckSucceeded"), "Notifications database connected in {DurationMs} ms.", stopwatch.ElapsedMilliseconds);
                        _log.LogInformation(new EventId(1200, "SchemaValidationStarted"), "Checking notifications schema.");
                        var version = await probe.ReadVersionAsync(connection, stoppingToken);
                        if (version != NotificationSchema.CurrentVersion)
                        {
                            _log.LogCritical(new EventId(1202, "SchemaValidationFailed"), "Notifications schema version {ActualVersion} does not match {ExpectedVersion}.", version, NotificationSchema.CurrentVersion);
                            return;
                        }

                        _log.LogInformation(new EventId(1201, "SchemaValidationSucceeded"), "Notifications schema version {Version} validated.", version);
                        ready = true;
                        _log.LogInformation(new EventId(1300, "BackgroundProcessingStarted"), "Notifications processing started. Batch {BatchSize}, concurrency {MaxConcurrency}, poll interval {PollingInterval}.", options.BatchSize, options.MaxConcurrency, options.PollingInterval);
                    }

                    await ProcessBatchAsync(stoppingToken);
                }
                catch (Exception ex) when (FindSqlException(ex) is { })
                {
                    // A persistence adapter may wrap a transient SqlException.
                    var sql = FindSqlException(ex)!;
                    if (sql.Number is 207 or 208)
                    {
                        _log.LogCritical(new EventId(1202, "SchemaValidationFailed"), "Notifications schema incompatible. SQL error {ErrorNumber}.", sql.Number);
                        return;
                    }

                    _log.LogError(ready ? new EventId(1400, "ProcessingCycleFailed") : new EventId(1102, "DatabaseConnectivityCheckFailed"),
                        "Notifications SQL operation failed. SQL error {ErrorNumber}; retry next poll.", sql.Number);
                    ready = false;
                }
                await Task.Delay(options.PollingInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            // Never log provider exception messages, which may contain secrets.
            _log.LogCritical(new EventId(1399, "BackgroundServiceUnhandledException"), "Notifications processing stopped: {ExceptionType}.", ex.GetType().Name);
        }
        finally
        {
            _log.LogInformation(new EventId(1301, "BackgroundProcessingStopping"), "Notifications processing stopping.");
            _log.LogInformation(new EventId(1302, "BackgroundProcessingStopped"), "Notifications processing stopped.");
        }
    }

    /// <summary>
    /// Traverses the inner-exception chain to find an underlying SQL Server failure.
    /// </summary>
    /// <param name="exception">Exception to inspect or classify without exposing its message.</param>
    /// <returns>The first SqlException found, or null.</returns>
    private static SqlException? FindSqlException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sql)
            {
                return sql;
            }
        }

        return null;
    }

    /// <summary>
    /// Claims bounded waves of messages and processes each wave concurrently.
    /// </summary>
    /// <remarks>
    /// Never claim more than the available concurrency capacity. The claim scope and each delivery scope are independent.
    /// </remarks>
    /// <param name="stoppingToken">Host shutdown token used to stop processing cooperatively.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    private async Task ProcessBatchAsync(CancellationToken stoppingToken)
    {
        // Claim only as many rows as can begin immediately; avoid leases expiring in a local queue.
        var remaining = options.BatchSize;
        while (remaining > 0 && !stoppingToken.IsCancellationRequested)
        {
            var count = Math.Min(remaining, options.MaxConcurrency);
            await using var claimScope = scopes.CreateAsyncScope();
            var store = claimScope.ServiceProvider.GetRequiredService<INotificationOutboxStore>();
            var claimStarted = Stopwatch.GetTimestamp();
            var claimed = await store.ClaimAsync(count, options.LeaseDuration, stoppingToken);
            if (claimed.Count == 0)
            {
                return;
            }

            _log.LogDebug(new EventId(1403, "NotificationBatchClaimed"), "Claimed {Count} notifications.", claimed.Count);
            await Task.WhenAll(claimed.Select(message => ProcessOneAsync(message, claimStarted, stoppingToken)));
            remaining -= count;
        }
    }

    /// <summary>
    /// Dispatches a claimed envelope and persists its terminal or retry state under the active lease.
    /// </summary>
    /// <remarks>
    /// Uses a monotonic remaining lease budget. Caller shutdown cancels delivery, but an acknowledged result can be recorded until lease expiry. Unexpected dispatcher resolution or sender failures become classified retryable failures. Oversized provider metadata is sanitized before storage.
    /// </remarks>
    /// <param name="message">Claimed notification with its current attempt count and fencing token.</param>
    /// <param name="claimStarted">Monotonic Stopwatch timestamp captured immediately before claiming the batch.</param>
    /// <param name="stoppingToken">Host shutdown token used to stop processing cooperatively.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    private async Task ProcessOneAsync(ClaimedNotification message, long claimStarted, CancellationToken stoppingToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<INotificationOutboxStore>();
        var id = message.Envelope.Id;
        // The DB sets the lease using its own UTC clock. A monotonic local elapsed
        // duration is a conservative budget even when the host clock differs.
        var leaseRemaining = options.LeaseDuration - Stopwatch.GetElapsedTime(claimStarted) - TimeSpan.FromSeconds(1);
        if (leaseRemaining <= TimeSpan.Zero)
        {
            _log.LogWarning(new EventId(1401, "NotificationLeaseElapsed"), "Notification {NotificationId} lease budget elapsed before dispatch; available for recovery.", id);
            return;
        }

        using var lease = new CancellationTokenSource(leaseRemaining);
        using var delivery = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, lease.Token);
        var token = delivery.Token;
        // A delivery already acknowledged by the provider must still be persisted
        // during graceful shutdown, bounded by the lease and the host stop timeout.
        var persistenceToken = lease.Token;
        try
        {
            NotificationDeliveryResult result;
            if (message.AttemptCount > options.Retry.MaxAttempts)
            {
                result = NotificationDeliveryResult.Failure(new("ATTEMPTS_EXHAUSTED", NotificationErrorKind.Permanent));
            }
            else
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
                    result = await dispatcher.DispatchAsync(message.Envelope, token)
                        ?? throw new InvalidOperationException("The dispatcher returned no result.");
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // A broken sender must not stop delivery for unrelated messages.
                    _log.LogError(new EventId(1504, "NotificationDispatchFailed"),
                        "Notification {NotificationId} dispatch failed. {ExceptionType}", id, ex.GetType().Name);
                    result = NotificationDeliveryResult.Failure(new("DISPATCH_UNEXPECTED_ERROR", NotificationErrorKind.Transient));
                }
            }

            if (result.Succeeded)
            {
                var providerMessageId = result.ProviderMessageId;
                if (providerMessageId?.Length > 256)
                {
                    // Delivery has already succeeded. Do not retry merely because metadata cannot fit.
                    _log.LogWarning(new EventId(1505, "ProviderMessageIdRejected"),
                        "Notification {NotificationId} provider identifier exceeds the storage limit.", id);
                    providerMessageId = null;
                }
                if (!await store.MarkSentAsync(id, message.LockToken, providerMessageId, persistenceToken))
                {
                    LogClaimLost(id);
                }
                return;
            }

            var error = result.Error!;
            if (error.ErrorCode.Length > 128)
            {
                _log.LogWarning(new EventId(1506, "ProviderErrorCodeRejected"),
                    "Notification {NotificationId} provider error code exceeds the storage limit.", id);
                error = new NotificationErrorClassification("PROVIDER_ERROR_CODE_INVALID", error.Kind, error.RetryAfter);
            }
            var retry = new RetryPolicy(options.Retry.MaxAttempts, options.Retry.InitialDelay, options.Retry.MaxDelay);
            var next = retry.NextAttempt(message.AttemptCount, error, DateTimeOffset.UtcNow);
            if (next is { } when)
            {
                if (await store.ScheduleRetryAsync(id, message.LockToken, error, when, persistenceToken))
                {
                    _log.LogWarning(new EventId(1501, "TelegramRetryScheduled"), "Notification {NotificationId} attempt {AttemptCount} retry at {NextAttemptAt}: {ErrorCode}.", id, message.AttemptCount, when, error.ErrorCode);
                }
                else
                {
                    LogClaimLost(id);
                }
            }
            else if (await store.MoveToDeadLetterAsync(id, message.LockToken, error, persistenceToken))
            {
                _log.LogError(new EventId(1502, "TelegramMessageDeadLettered"), "Notification {NotificationId} attempt {AttemptCount} dead-lettered: {ErrorCode}.", id, message.AttemptCount, error.ErrorCode);
            }
            else
            {
                LogClaimLost(id);
            }
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested && lease.IsCancellationRequested)
        {
            _log.LogWarning(new EventId(1401, "NotificationLeaseElapsed"), "Notification {NotificationId} lease elapsed; available for recovery.", id);
        }
    }

    /// <summary>
    /// Emits a structured warning when a fenced state update no longer owns the message.
    /// </summary>
    /// <param name="id">Nonempty notification identifier; when optional, null requests generation.</param>
    private void LogClaimLost(Guid id)
    {
        _log.LogWarning(new EventId(1402, "NotificationClaimLost"), "Notification {NotificationId} claim no longer owned.", id);
    }
}
