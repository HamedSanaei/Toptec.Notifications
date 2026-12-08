using System.Transactions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Infrastructure.Persistence.Repositories;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

public sealed class OutboxPersistenceIntegrationTests
{
    [SqlServerFact]
    public async Task Versioned_migration_script_is_idempotent()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        var scriptPath = Path.Combine(
            AppContext.BaseDirectory,
            "notifications-migration-0.1.0.sql");
        var script = await File.ReadAllTextAsync(scriptPath);

        await SqlScriptRunner.ExecuteAsync(database.ConnectionString, script);
        await SqlScriptRunner.ExecuteAsync(database.ConnectionString, script);

        await using var connection = new Microsoft.Data.SqlClient.SqlConnection(
            database.ConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT [Version]
            FROM [notifications].[SchemaVersions]
            WHERE [Component] = N'Toptec.Notifications';
            """;

        var version = (int?)await command.ExecuteScalarAsync();

        Assert.Equal(1, version);
    }

    [SqlServerFact]
    public async Task Publisher_enforces_database_idempotency_and_ignores_ambient_transactions()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);
        var message = CreateMessage("sale-123-created", "Sale created.");

        NotificationPublishResult queued;

        using (new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions
            {
                IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted
            },
            TransactionScopeAsyncFlowOption.Enabled))
        {
            queued = await publisher.PublishAsync(message);
        }

        Assert.Equal(NotificationPublishStatus.Queued, queued.Status);
        Assert.NotNull(queued.NotificationId);

        var duplicate = await publisher.PublishAsync(message);
        var conflict = await publisher.PublishAsync(
            CreateMessage("sale-123-created", "Different content."));

        Assert.Equal(NotificationPublishStatus.AlreadyExists, duplicate.Status);
        Assert.Equal(queued.NotificationId, duplicate.NotificationId);
        Assert.Equal(NotificationPublishStatus.IdempotencyConflict, conflict.Status);
        Assert.Equal(queued.NotificationId, conflict.NotificationId);

        await using var context = database.CreateDbContext();
        Assert.Equal(1, await context.OutboxMessages.CountAsync());
    }

    [SqlServerFact]
    public async Task Atomic_claims_are_exclusive_and_expired_leases_can_be_reclaimed()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);

        for (var index = 0; index < 20; index++)
        {
            var result = await publisher.PublishAsync(
                CreateMessage($"claim-{index}", $"Notification {index}."));
            Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        }

        await using var firstContext = database.CreateDbContext();
        await using var secondContext = database.CreateDbContext();

        var firstStore = new SqlServerNotificationOutboxStore(firstContext);
        var secondStore = new SqlServerNotificationOutboxStore(secondContext);

        var batches = await Task.WhenAll(
            firstStore.ClaimAsync(10, TimeSpan.FromMinutes(2)),
            secondStore.ClaimAsync(10, TimeSpan.FromMinutes(2)));

        Assert.Equal(10, batches[0].Count);
        Assert.Equal(10, batches[1].Count);

        var claimed = batches.SelectMany(batch => batch).ToArray();

        Assert.Equal(20, claimed.Length);
        Assert.Equal(20, claimed.Select(item => item.Envelope.Id).Distinct().Count());
        Assert.Equal(20, claimed.Select(item => item.LockToken).Distinct().Count());
        Assert.All(claimed, item => Assert.Equal(1, item.AttemptCount));

        var firstClaim = claimed[0];

        Assert.False(await secondStore.MarkSentAsync(
            firstClaim.Envelope.Id,
            Guid.NewGuid()));

        Assert.True(await firstStore.MarkSentAsync(
            firstClaim.Envelope.Id,
            firstClaim.LockToken,
            "provider-123"));

        var newMessage = await publisher.PublishAsync(
            CreateMessage("expired-lease", "Lease recovery."));
        Assert.Equal(NotificationPublishStatus.Queued, newMessage.Status);

        var initialLease = Assert.Single(
            await firstStore.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        await secondContext.OutboxMessages
            .Where(message => message.Id == initialLease.Envelope.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                message => message.LockedUntil,
                (DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(-1)));

        var reclaimedLease = Assert.Single(
            await secondStore.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        Assert.Equal(initialLease.Envelope.Id, reclaimedLease.Envelope.Id);
        Assert.NotEqual(initialLease.LockToken, reclaimedLease.LockToken);
        Assert.Equal(2, reclaimedLease.AttemptCount);

        Assert.False(await firstStore.MarkSentAsync(
            initialLease.Envelope.Id,
            initialLease.LockToken));

        Assert.True(await secondStore.MarkSentAsync(
            reclaimedLease.Envelope.Id,
            reclaimedLease.LockToken));
    }

    [SqlServerFact]
    public async Task Retry_schedule_and_dead_letter_transitions_require_the_current_lock_token()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);
        var publishResult = await publisher.PublishAsync(
            CreateMessage("retry-flow", "Retry me."));
        Assert.Equal(NotificationPublishStatus.Queued, publishResult.Status);

        await using var context = database.CreateDbContext();
        var store = new SqlServerNotificationOutboxStore(context);
        var claim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        var transientError = new NotificationErrorClassification(
            "TEMPORARY_FAILURE",
            NotificationErrorKind.Transient);

        Assert.True(await store.ScheduleRetryAsync(
            claim.Envelope.Id,
            claim.LockToken,
            transientError,
            DateTimeOffset.UtcNow.AddHours(1)));

        Assert.Empty(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        await context.OutboxMessages
            .Where(message => message.Id == claim.Envelope.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                message => message.NextAttemptAt,
                (DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(-1)));

        var retryClaim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        var permanentError = new NotificationErrorClassification(
            "INVALID_RECIPIENT",
            NotificationErrorKind.Permanent);

        Assert.False(await store.MoveToDeadLetterAsync(
            retryClaim.Envelope.Id,
            claim.LockToken,
            permanentError));

        Assert.True(await store.MoveToDeadLetterAsync(
            retryClaim.Envelope.Id,
            retryClaim.LockToken,
            permanentError));

        var persisted = await context.OutboxMessages
            .AsNoTracking()
            .SingleAsync(message => message.Id == claim.Envelope.Id);

        Assert.Equal(NotificationOutboxStatus.DeadLetter, persisted.Status);
        Assert.Equal("INVALID_RECIPIENT", persisted.LastErrorCode);
        Assert.Null(persisted.LockToken);
        Assert.Null(persisted.LockedUntil);
        Assert.Null(persisted.NextAttemptAt);
    }

    private static SqlNotificationPublisher CreatePublisher(string connectionString)
    {
        return new SqlNotificationPublisher(
            new NotificationsOptions
            {
                SourceSystem = "PersistenceIntegrationTests",
                ConnectionString = connectionString
            },
            NullLogger<SqlNotificationPublisher>.Instance);
    }

    private static NotificationMessage CreateMessage(string idempotencyKey, string text)
    {
        return new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent(text),
            IdempotencyKey = idempotencyKey
        };
    }
}
