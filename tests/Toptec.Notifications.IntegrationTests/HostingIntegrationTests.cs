using Microsoft.EntityFrameworkCore;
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

public sealed class HostingIntegrationTests
{
    private const string Unreachable = "Server=127.0.0.1,1;Database=Notifications;User ID=test;Password=test;Connect Timeout=1;TrustServerCertificate=true";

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
                await using var context = database.CreateDbContext();
                var row = await context.OutboxMessages.AsNoTracking().SingleAsync(timeout.Token);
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
                await using var context = database.CreateDbContext();
                var rows = await context.OutboxMessages.AsNoTracking().ToListAsync(timeout.Token);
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
        await using var context = database.CreateDbContext();
        var row = await context.OutboxMessages.AsNoTracking().SingleAsync(timeout.Token);
        Assert.Equal(NotificationOutboxStatus.Sent, row.Status);
        Assert.Equal("ack-at-shutdown", row.ProviderMessageId);
    }

    private sealed class AcknowledgeOnCancellationSender : INotificationChannelSender
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public NotificationChannel Channel => NotificationChannel.Telegram;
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

    private sealed class WrappedErrorStore(Microsoft.Data.SqlClient.SqlException sqlError) : INotificationOutboxStore
    {
        private int _calls;
        public TaskCompletionSource Recovered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<ClaimedNotification>> ClaimAsync(int batchSize, TimeSpan leaseDuration, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                throw new InvalidOperationException("Simulated EF wrapper", sqlError);
            }
            Recovered.TrySetResult();
            return Task.FromResult<IReadOnlyList<ClaimedNotification>>([]);
        }
        public Task<bool> MarkSentAsync(Guid notificationId, Guid lockToken, string? providerMessageId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> ScheduleRetryAsync(Guid notificationId, Guid lockToken, NotificationErrorClassification error, DateTimeOffset nextAttemptAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> MoveToDeadLetterAsync(Guid notificationId, Guid lockToken, NotificationErrorClassification error, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class TransientSender : INotificationChannelSender
    {
        public NotificationChannel Channel => NotificationChannel.Telegram;
        public Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
            => Task.FromResult(NotificationDeliveryResult.Failure(new("TEST_TRANSIENT", NotificationErrorKind.Transient, TimeSpan.FromMinutes(5))));
    }

    private sealed class FakeSender : INotificationChannelSender
    {
        public NotificationChannel Channel => NotificationChannel.Telegram;
        public Task<NotificationDeliveryResult> SendAsync(NotificationEnvelope notification, CancellationToken cancellationToken = default)
            => Task.FromResult(NotificationDeliveryResult.Success("fake-id"));
    }
}
