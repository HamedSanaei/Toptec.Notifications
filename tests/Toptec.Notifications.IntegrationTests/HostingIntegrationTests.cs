using Microsoft.Data.SqlClient;
using System.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Hosting.DependencyInjection;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Exercises hosted worker startup, delivery, retry, shutdown and failure isolation.
/// </summary>
/// <remarks>
/// SQL Server cases use isolated temporary databases and fake senders; no production Telegram requests are made.
/// </remarks>
public sealed class HostingIntegrationTests
{
    private const string Unreachable = "Server=127.0.0.1,1;Database=Notifications;User ID=test;Password=test;Connect Timeout=1;TrustServerCertificate=true";

    /// <summary>
    /// Verifies that disabled worker does not connect and registration is idempotent.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Disabled_worker_does_not_connect_and_registration_is_idempotent()
    {
        var services = new ServiceCollection();
        var builder = services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = Unreachable; });
        builder.AddBackgroundProcessing(o => o.Enabled = false).AddBackgroundProcessing(_ => throw new InvalidOperationException());
        builder.AddTelegram(o => o.BotToken = "invalid");
        await using var provider = services.BuildServiceProvider();
        var hosted = Assert.Single(provider.GetServices<IHostedService>());
        await hosted.StartAsync(CancellationToken.None);
        await ((BackgroundService)hosted).ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await hosted.StopAsync(CancellationToken.None);
        Assert.NotNull(provider.GetRequiredService<INotificationPublisher>());
    }

    /// <summary>
    /// Verifies that invalid worker configuration does not fault hosted service.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Invalid_worker_configuration_does_not_fault_hosted_service()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = Unreachable; })
            .AddBackgroundProcessing(o => o.BatchSize = 0);
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetRequiredService<IHostedService>();
        await hosted.StartAsync(CancellationToken.None);
        await ((BackgroundService)hosted).ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        await hosted.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// Verifies that worker delivers queued notification without migrating.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Worker_delivers_queued_notification_without_migrating()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(100));
        services.AddSingleton<INotificationChannelSender, FakeSender>();
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        var result = await publisher.PublishAsync(new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("test"),
            IdempotencyKey = "host-test"
        });
        Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            while (true)
            {
                var row = Assert.Single(await database.ReadRowsAsync(timeout.Token));
                if (row.Status == NotificationOutboxStatus.Sent)
                {
                    Assert.Equal("fake-id", row.ProviderMessageId);
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Verifies that missing schema stops worker without creating tables.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Missing_schema_stops_worker_without_creating_tables()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(_ => { });
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetRequiredService<IHostedService>();
        await hosted.StartAsync(CancellationToken.None);
        await ((BackgroundService)hosted).ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(30));
        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT OBJECT_ID(N'notifications.OutboxMessages')";
        Assert.Equal(DBNull.Value, await command.ExecuteScalarAsync());
        await hosted.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// Verifies that unreachable database retries without faulting worker.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [Fact]
    public async Task Unreachable_database_retries_without_faulting_worker()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = Unreachable; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(50));
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetRequiredService<IHostedService>();
        await hosted.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.False(((BackgroundService)hosted).ExecuteTask!.IsCompleted);
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Verifies that worker schedules transient retry and deadletters unconfigured channel.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Worker_schedules_transient_retry_and_deadletters_unconfigured_channel()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(100));
        services.AddSingleton<INotificationChannelSender, TransientSender>();
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        foreach (var channel in new[] { NotificationChannel.Telegram, NotificationChannel.Sms })
        {
            var result = await publisher.PublishAsync(new NotificationMessage
            {
                Channel = channel,
                Content = new TextContent("test"),
                IdempotencyKey = $"host-{channel}"
            });
            Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        }

        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            while (true)
            {
                var rows = await database.ReadRowsAsync(timeout.Token);
                if (rows.Any(r => r.Status == NotificationOutboxStatus.RetryScheduled)
                    && rows.Any(r => r.Status == NotificationOutboxStatus.DeadLetter))
                {
                    Assert.All(rows, r => Assert.Equal(1, r.AttemptCount));
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Verifies that shutdown persists provider acknowledgement received during cancellation.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Shutdown_persists_provider_acknowledgement_received_during_cancellation()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(50));
        var sender = new AcknowledgeOnCancellationSender();
        services.AddSingleton<INotificationChannelSender>(sender);
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        var result = await publisher.PublishAsync(new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("test"),
            IdempotencyKey = "stop-ack"
        });
        Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            await sender.Started.Task.WaitAsync(timeout.Token);
        }
        finally
        {
            await hosted.StopAsync(timeout.Token);
        }
        var row = Assert.Single(await database.ReadRowsAsync(timeout.Token));
        Assert.Equal(NotificationOutboxStatus.Sent, row.Status);
        Assert.Equal("ack-at-shutdown", row.ProviderMessageId);
    }

    /// <summary>
    /// Simulates a provider acknowledgment racing with graceful worker cancellation.
    /// </summary>
    private sealed class AcknowledgeOnCancellationSender : INotificationChannelSender
    {
        /// <summary>
        /// Gets the completion signal set when dispatch begins.
        /// </summary>
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>
        /// Gets the simulated Telegram channel.
        /// </summary>
        public NotificationChannel Channel => NotificationChannel.Telegram;
        /// <summary>
        /// Waits for cancellation and then simulates an acknowledged send.
        /// </summary>
        /// <param name="notification">Validated notification envelope to dispatch.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding a successful delivery result.</returns>
        public async Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Model a provider acknowledgment racing with host shutdown.
            }
            return NotificationDeliveryResult.Success("ack-at-shutdown");
        }
    }

    /// <summary>
    /// Verifies that wrapped sql error retries processing cycle.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Wrapped_sql_error_retries_processing_cycle()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        Microsoft.Data.SqlClient.SqlException sqlError;
        await using (var connection = new Microsoft.Data.SqlClient.SqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "THROW 51001, 'Simulated transient claim failure', 1;";
            sqlError = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => command.ExecuteNonQueryAsync());
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(50));
        var store = new WrappedErrorStore(sqlError);
        services.AddSingleton<INotificationOutboxStore>(store);
        await using var provider = services.BuildServiceProvider();
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            await store.Recovered.Task.WaitAsync(timeout.Token);
            Assert.False(((BackgroundService)hosted).ExecuteTask!.IsCompleted);
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Simulates one SQL failure wrapped by another exception, followed by recovery.
    /// </summary>
    /// <param name="sqlError">Real SQL exception captured from the test database.</param>
    private sealed class WrappedErrorStore(Microsoft.Data.SqlClient.SqlException sqlError) : INotificationOutboxStore
    {
        private int _calls;
        /// <summary>
        /// Gets the completion signal indicating the next claim attempt succeeded.
        /// </summary>
        public TaskCompletionSource Recovered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        /// <summary>
        /// Throws a wrapped SQL error on the first call and signals recovery on the next.
        /// </summary>
        /// <param name="batchSize">Maximum number of messages to claim in this operation.</param>
        /// <param name="leaseDuration">Positive claim duration used to calculate the expiration.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding an empty batch after recovery.</returns>
        public Task<IReadOnlyList<ClaimedNotification>> ClaimAsync(int batchSize, TimeSpan leaseDuration, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                throw new InvalidOperationException("Simulated EF wrapper", sqlError);
            }
            Recovered.TrySetResult();
            return Task.FromResult<IReadOnlyList<ClaimedNotification>>([]);
        }
        /// <summary>
        /// Rejects an unexpected Sent transition in this claim-only test double.
        /// </summary>
        /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
        /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
        /// <param name="providerMessageId">Optional nonblank provider-assigned message identifier.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>No result; the method always throws.</returns>
        /// <exception cref="NotSupportedException">The test double does not implement state transitions.</exception>
        public Task<bool> MarkSentAsync(Guid notificationId, Guid lockToken, string? providerMessageId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        /// <summary>
        /// Rejects an unexpected retry transition in this claim-only test double.
        /// </summary>
        /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
        /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
        /// <param name="error">Provider-independent failure classification.</param>
        /// <param name="nextAttemptAt">Nondefault time at which the message becomes eligible for retry.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>No result; the method always throws.</returns>
        /// <exception cref="NotSupportedException">The test double does not implement state transitions.</exception>
        public Task<bool> ScheduleRetryAsync(Guid notificationId, Guid lockToken, NotificationErrorClassification error, DateTimeOffset nextAttemptAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        /// <summary>
        /// Rejects an unexpected dead-letter transition in this claim-only test double.
        /// </summary>
        /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
        /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
        /// <param name="error">Provider-independent failure classification.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>No result; the method always throws.</returns>
        /// <exception cref="NotSupportedException">The test double does not implement state transitions.</exception>
        public Task<bool> MoveToDeadLetterAsync(Guid notificationId, Guid lockToken, NotificationErrorClassification error, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    /// <summary>
    /// Verifies that worker only claims its own source system.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Worker_only_claims_its_own_source_system()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o => o.PollingInterval = TimeSpan.FromMilliseconds(50));
        services.AddSingleton<INotificationChannelSender, FakeSender>();
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        var other = new Toptec.Notifications.ClientSdk.Publishing.SqlNotificationPublisher(
            new Toptec.Notifications.ClientSdk.Models.NotificationsOptions
            {
                SourceSystem = "Other",
                ConnectionString = database.ConnectionString
            });
        var foreign = await other.PublishAsync(new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("foreign"),
            IdempotencyKey = "shared-key"
        });
        var own = await publisher.PublishAsync(new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("own"),
            IdempotencyKey = "shared-key"
        });
        Assert.Equal(NotificationPublishStatus.Queued, foreign.Status);
        Assert.Equal(NotificationPublishStatus.Queued, own.Status);
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            while (true)
            {
                var rows = await database.ReadRowsAsync(timeout.Token);
                var ownRow = Assert.Single(rows, r => r.SourceSystem == "Test");
                if (ownRow.Status == NotificationOutboxStatus.Sent)
                {
                    var foreignRow = Assert.Single(rows, r => r.SourceSystem == "Other");
                    Assert.Equal(NotificationOutboxStatus.Pending, foreignRow.Status);
                    Assert.Equal(0, foreignRow.AttemptCount);
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Verifies that broken sender and oversized metadata do not stop processing other messages.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Broken_sender_and_oversized_metadata_do_not_stop_processing_other_messages()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o =>
            {
                o.PollingInterval = TimeSpan.FromMilliseconds(50);
                o.MaxConcurrency = 1;
                o.Retry.MaxAttempts = 1;
            });
        services.AddSingleton<INotificationChannelSender, BrokenSender>();
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        foreach (var key in new[] { "throws", "long-error", "long-id", "valid" })
        {
            var result = await publisher.PublishAsync(new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent(key),
                IdempotencyKey = key
            });
            Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        }
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            while (true)
            {
                var rows = (await database.ReadRowsAsync(timeout.Token)).ToDictionary(r => r.IdempotencyKey);
                if (rows.Values.All(r => r.Status is NotificationOutboxStatus.Sent or NotificationOutboxStatus.DeadLetter))
                {
                    Assert.Equal(NotificationOutboxStatus.DeadLetter, rows["throws"].Status);
                    Assert.Equal("DISPATCH_UNEXPECTED_ERROR", rows["throws"].LastErrorCode);
                    Assert.Equal(NotificationOutboxStatus.DeadLetter, rows["long-error"].Status);
                    Assert.Equal("PROVIDER_ERROR_CODE_INVALID", rows["long-error"].LastErrorCode);
                    Assert.Equal(NotificationOutboxStatus.Sent, rows["long-id"].Status);
                    Assert.Null(rows["long-id"].ProviderMessageId);
                    Assert.Equal(NotificationOutboxStatus.Sent, rows["valid"].Status);
                    Assert.Equal("valid-id", rows["valid"].ProviderMessageId);
                    Assert.False(((BackgroundService)hosted).ExecuteTask!.IsCompleted);
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Ensures a transient sender construction failure is isolated to the affected message.
    /// </summary>
    /// <returns>A task completing after the worker recovers and delivers both messages.</returns>
    [SqlServerFact]
    public async Task Sender_resolution_failure_does_not_stop_worker()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var services = new ServiceCollection();
        services.AddToptecNotifications(o => { o.SourceSystem = "Test"; o.ConnectionString = database.ConnectionString; })
            .AddBackgroundProcessing(o =>
            {
                o.PollingInterval = TimeSpan.FromMilliseconds(50);
                o.MaxConcurrency = 1;
                o.Retry.InitialDelay = TimeSpan.FromMilliseconds(100);
            });
        var calls = 0;
        services.AddScoped<INotificationChannelSender>(_ =>
            Interlocked.Increment(ref calls) == 1
                ? throw new InvalidOperationException("Simulated DI failure")
                : new FakeSender());
        await using var provider = services.BuildServiceProvider();
        var publisher = provider.GetRequiredService<INotificationPublisher>();
        foreach (var key in new[] { "first", "second" })
        {
            Assert.Equal(NotificationPublishStatus.Queued, (await publisher.PublishAsync(new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent(key),
                IdempotencyKey = key
            })).Status);
        }
        var hosted = provider.GetRequiredService<IHostedService>();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await hosted.StartAsync(timeout.Token);
        try
        {
            while (true)
            {
                var rows = await database.ReadRowsAsync(timeout.Token);
                if (rows.All(row => row.Status == NotificationOutboxStatus.Sent))
                {
                    Assert.Equal(2, rows.Count);
                    Assert.Equal(3, rows.Sum(row => row.AttemptCount));
                    Assert.False(((BackgroundService)hosted).ExecuteTask!.IsCompleted);
                    break;
                }
                await Task.Delay(100, timeout.Token);
            }
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Simulates an exception, oversized error metadata, oversized success metadata and a normal successful send based on the idempotency key.
    /// </summary>
    private sealed class BrokenSender : INotificationChannelSender
    {
        /// <summary>
        /// Gets the simulated Telegram channel.
        /// </summary>
        public NotificationChannel Channel => NotificationChannel.Telegram;
        /// <summary>
        /// Returns or throws the outcome selected by the test notification's key.
        /// </summary>
        /// <param name="notification">Validated notification envelope to dispatch.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding the simulated provider outcome unless the test case throws.</returns>
        public Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
            => notification.IdempotencyKey.Value switch
            {
                "throws" => throw new InvalidOperationException("Simulated provider exception"),
                "long-error" => Task.FromResult(NotificationDeliveryResult.Failure(new(new string('A', 129), NotificationErrorKind.Permanent))),
                "long-id" => Task.FromResult(NotificationDeliveryResult.Success(new string('X', 257))),
                _ => Task.FromResult(NotificationDeliveryResult.Success("valid-id"))
            };
    }

    /// <summary>
    /// Simulates a transient Telegram failure with a provider-requested five-minute retry delay.
    /// </summary>
    private sealed class TransientSender : INotificationChannelSender
    {
        /// <summary>
        /// Gets the simulated Telegram channel.
        /// </summary>
        public NotificationChannel Channel => NotificationChannel.Telegram;
        /// <summary>
        /// Returns a transient delivery failure without external I/O.
        /// </summary>
        /// <param name="notification">Validated notification envelope to dispatch.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding the configured transient failure.</returns>
        public Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
            => Task.FromResult(NotificationDeliveryResult.Failure(new("TEST_TRANSIENT", NotificationErrorKind.Transient, TimeSpan.FromMinutes(5))));
    }

    /// <summary>
    /// Simulates successful delivery without external I/O.
    /// </summary>
    private sealed class FakeSender : INotificationChannelSender
    {
        /// <summary>
        /// Gets the simulated Telegram channel.
        /// </summary>
        public NotificationChannel Channel => NotificationChannel.Telegram;
        /// <summary>
        /// Returns a successful delivery with a deterministic test identifier.
        /// </summary>
        /// <param name="notification">Validated notification envelope to dispatch.</param>
        /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
        /// <returns>A task yielding a successful result.</returns>
        public Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
            => Task.FromResult(NotificationDeliveryResult.Success("fake-id"));
    }
}
