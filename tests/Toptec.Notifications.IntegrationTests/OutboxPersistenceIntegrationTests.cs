using System.Security.Cryptography;
using System.Text;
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

/// <summary>
/// Exercises migrations, idempotency, concurrent claims, corruption handling and fenced lifecycle transitions against SQL Server.
/// </summary>
public sealed class OutboxPersistenceIntegrationTests
{

    /// <summary>
    /// Verifies that versioned migration script is idempotent.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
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

    /// <summary>
    /// Verifies that publisher enforces database idempotency and ignores ambient transactions.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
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

    /// <summary>
    /// Verifies that concurrent publish requests with the same idempotency key create one row.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Concurrent_publish_requests_with_the_same_idempotency_key_create_one_row()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);
        var message = CreateMessage("concurrent-publish", "Same request.");
        var results = await Task.WhenAll(
            Enumerable.Range(0, 12)
                .Select(_ => publisher.PublishAsync(message)));

        Assert.Single(results, result => result.Status == NotificationPublishStatus.Queued);
        Assert.Equal(
            11,
            results.Count(result => result.Status == NotificationPublishStatus.AlreadyExists));
        Assert.Single(results.Select(result => result.NotificationId).Distinct());

        await using var context = database.CreateDbContext();
        Assert.Equal(1, await context.OutboxMessages.CountAsync());
    }

    /// <summary>
    /// Verifies that atomic claims are exclusive and expired leases can be reclaimed.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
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

    /// <summary>
    /// Verifies that claim dead letters invalid payloads without blocking valid messages.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Claim_dead_letters_invalid_payloads_without_blocking_valid_messages()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);
        var hashMismatch = await publisher.PublishAsync(
            CreateMessage("corrupt-payload-hash", "Original payload."));
        var unsupportedVersion = await publisher.PublishAsync(
            CreateMessage("unsupported-payload-version", "Original version."));
        var valid = await publisher.PublishAsync(
            CreateMessage("valid-after-corruption", "Valid payload."));

        Assert.Equal(NotificationPublishStatus.Queued, hashMismatch.Status);
        Assert.Equal(NotificationPublishStatus.Queued, unsupportedVersion.Status);
        Assert.Equal(NotificationPublishStatus.Queued, valid.Status);

        const string tamperedPayload =
            """{"version":1,"contentType":"text","text":"Tampered payload.","recipient":null,"correlationId":null}""";
        const string unsupportedPayload =
            """{"version":2,"contentType":"text","text":"Unsupported payload.","recipient":null,"correlationId":null}""";
        var unsupportedPayloadHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(unsupportedPayload)));

        await using var context = database.CreateDbContext();

        await context.OutboxMessages
            .Where(message => message.Id == hashMismatch.NotificationId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                message => message.Payload,
                tamperedPayload));

        await context.OutboxMessages
            .Where(message => message.Id == unsupportedVersion.NotificationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(message => message.Payload, unsupportedPayload)
                .SetProperty(message => message.PayloadVersion, 2)
                .SetProperty(message => message.PayloadHash, unsupportedPayloadHash));

        var store = new SqlServerNotificationOutboxStore(context);
        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(2));

        var validClaim = Assert.Single(claimed);
        Assert.Equal(valid.NotificationId, validClaim.Envelope.Id);
        Assert.Equal("Valid payload.", Assert.IsType<TextContent>(validClaim.Envelope.Content).Text);

        var corruptedRow = await context.OutboxMessages
            .AsNoTracking()
            .SingleAsync(message => message.Id == hashMismatch.NotificationId);
        var unsupportedRow = await context.OutboxMessages
            .AsNoTracking()
            .SingleAsync(message => message.Id == unsupportedVersion.NotificationId);

        Assert.Equal(NotificationOutboxStatus.DeadLetter, corruptedRow.Status);
        Assert.Equal("PAYLOAD_HASH_MISMATCH", corruptedRow.LastErrorCode);
        Assert.Equal(NotificationOutboxStatus.DeadLetter, unsupportedRow.Status);
        Assert.Equal("PAYLOAD_INVALID", unsupportedRow.LastErrorCode);
        Assert.Null(corruptedRow.LockToken);
        Assert.Null(unsupportedRow.LockToken);
        Assert.Null(corruptedRow.LockedUntil);
        Assert.Null(unsupportedRow.LockedUntil);
    }

    /// <summary>
    /// Verifies that retry schedule and dead letter transitions require the current lock token.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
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

    /// <summary>
    /// Verifies that expired lease cannot finalize any state before reclaim.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Expired_lease_cannot_finalize_any_state_before_reclaim()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var publisher = CreatePublisher(database.ConnectionString);
        await publisher.PublishAsync(CreateMessage("lease-fence", "Lease fence."));
        await using var context = database.CreateDbContext();
        var store = new SqlServerNotificationOutboxStore(context);
        var claim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));
        await context.OutboxMessages.Where(x => x.Id == claim.Envelope.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.LockedUntil,
                (DateTimeOffset?)DateTimeOffset.UtcNow.AddMinutes(-1)));
        var error = new NotificationErrorClassification("TEMP", NotificationErrorKind.Transient);
        Assert.False(await store.MarkSentAsync(claim.Envelope.Id, claim.LockToken));
        Assert.False(await store.ScheduleRetryAsync(claim.Envelope.Id, claim.LockToken, error, DateTimeOffset.UtcNow.AddMinutes(1)));
        Assert.False(await store.MoveToDeadLetterAsync(claim.Envelope.Id, claim.LockToken, error));
        var reclaimed = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));
        Assert.NotEqual(claim.LockToken, reclaimed.LockToken);
        Assert.True(await store.MarkSentAsync(reclaimed.Envelope.Id, reclaimed.LockToken));
    }

    /// <summary>
    /// Verifies that outbox store rejects error codes that exceed the database column limit.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Outbox_store_rejects_error_codes_that_exceed_the_database_column_limit()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = CreatePublisher(database.ConnectionString);
        var publishResult = await publisher.PublishAsync(
            CreateMessage("long-error-code", "Validate error code storage."));
        Assert.Equal(NotificationPublishStatus.Queued, publishResult.Status);

        await using var context = database.CreateDbContext();
        var store = new SqlServerNotificationOutboxStore(context);
        var claim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));

        var transientError = new NotificationErrorClassification(
            new string('A', 129),
            NotificationErrorKind.Transient);
        var permanentError = new NotificationErrorClassification(
            new string('B', 129),
            NotificationErrorKind.Permanent);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await store.ScheduleRetryAsync(
                claim.Envelope.Id,
                claim.LockToken,
                transientError,
                DateTimeOffset.UtcNow.AddMinutes(1)));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await store.MoveToDeadLetterAsync(
                claim.Envelope.Id,
                claim.LockToken,
                permanentError));

        var persisted = await context.OutboxMessages
            .AsNoTracking()
            .SingleAsync(message => message.Id == claim.Envelope.Id);

        Assert.Equal(NotificationOutboxStatus.Processing, persisted.Status);
        Assert.Equal(claim.LockToken, persisted.LockToken);
        Assert.Null(persisted.NextAttemptAt);
    }

    /// <summary>
    /// Creates a publisher configured for the isolated integration-test database.
    /// </summary>
    /// <param name="connectionString">SQL Server connection string; do not expose credentials.</param>
    /// <returns>A publisher using the fixed integration-test source.</returns>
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

    /// <summary>
    /// Creates a plain-text Telegram message with the supplied key and content.
    /// </summary>
    /// <param name="idempotencyKey">Stable business-event key within the source and channel.</param>
    /// <param name="text">Plain-text content of the notification.</param>
    /// <returns>The test notification request.</returns>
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
