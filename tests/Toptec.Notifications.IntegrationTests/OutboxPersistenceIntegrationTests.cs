using System.Security.Cryptography;
using System.Text;
using System.Transactions;
using Microsoft.Data.SqlClient;
using System.Data;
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
            "migrations", "V001__InitialOutbox.sql");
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

        Assert.Single(await database.ReadRowsAsync());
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

        Assert.Single(await database.ReadRowsAsync());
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


        var firstStore = new SqlServerNotificationOutboxStore(database.ConnectionString);
        var secondStore = new SqlServerNotificationOutboxStore(database.ConnectionString);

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

        await database.ExecuteAsync("UPDATE [notifications].[OutboxMessages] SET [LockedUntil] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [Id] = @Id",
            new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = initialLease.Envelope.Id });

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


        await database.ExecuteAsync("UPDATE [notifications].[OutboxMessages] SET [Payload] = @Payload WHERE [Id] = @Id",
            new SqlParameter("@Payload", SqlDbType.NVarChar, -1) { Value = tamperedPayload },
            new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = hashMismatch.NotificationId!.Value });

        await database.ExecuteAsync("UPDATE [notifications].[OutboxMessages] SET [Payload] = @Payload, [PayloadVersion] = 2, [PayloadHash] = @Hash WHERE [Id] = @Id",
            new SqlParameter("@Payload", SqlDbType.NVarChar, -1) { Value = unsupportedPayload },
            new SqlParameter("@Hash", SqlDbType.Char, 64) { Value = unsupportedPayloadHash },
            new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = unsupportedVersion.NotificationId!.Value });

        var store = new SqlServerNotificationOutboxStore(database.ConnectionString);
        var claimed = await store.ClaimAsync(10, TimeSpan.FromMinutes(2));

        var validClaim = Assert.Single(claimed);
        Assert.Equal(valid.NotificationId, validClaim.Envelope.Id);
        Assert.Equal("Valid payload.", Assert.IsType<TextContent>(validClaim.Envelope.Content).Text);

        var corruptedRow = (await database.ReadRowsAsync()).Single(message => message.Id == hashMismatch.NotificationId);
        var unsupportedRow = (await database.ReadRowsAsync()).Single(message => message.Id == unsupportedVersion.NotificationId);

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

        var store = new SqlServerNotificationOutboxStore(database.ConnectionString);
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

        await database.ExecuteAsync("UPDATE [notifications].[OutboxMessages] SET [NextAttemptAt] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [Id] = @Id",
            new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = claim.Envelope.Id });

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

        var persisted = (await database.ReadRowsAsync()).Single(message => message.Id == claim.Envelope.Id);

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
        var store = new SqlServerNotificationOutboxStore(database.ConnectionString);
        var claim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));
        await database.ExecuteAsync("UPDATE [notifications].[OutboxMessages] SET [LockedUntil] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [Id] = @Id",
            new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = claim.Envelope.Id });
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

        var store = new SqlServerNotificationOutboxStore(database.ConnectionString);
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

        var persisted = (await database.ReadRowsAsync()).Single(message => message.Id == claim.Envelope.Id);

        Assert.Equal(NotificationOutboxStatus.Processing, persisted.Status);
        Assert.Equal(claim.LockToken, persisted.LockToken);
        Assert.Null(persisted.NextAttemptAt);
    }

    /// <summary>
    /// Proves that the previous EF-generated schema is accepted without changing any queued data or legacy history.
    /// </summary>
    [SqlServerFact]
    public async Task Legacy_version_one_database_is_adopted_without_data_loss()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        var legacy = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "LegacyV001.sql"));
        await SqlScriptRunner.ExecuteAsync(database.ConnectionString, legacy);
        var publisher = CreatePublisher(database.ConnectionString);
        var message = CreateMessage("legacy-message", "Existing message");
        var queued = await publisher.PublishAsync(message);
        Assert.Equal(NotificationPublishStatus.Queued, queued.Status);
        var before = Assert.Single(await database.ReadRowsAsync());

        await database.MigrateAsync();
        await database.MigrateAsync();

        Assert.Equal(before, Assert.Single(await database.ReadRowsAsync()));
        var duplicate = await publisher.PublishAsync(message);
        Assert.Equal(NotificationPublishStatus.AlreadyExists, duplicate.Status);
        Assert.Equal(queued.NotificationId, duplicate.NotificationId);
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM [notifications].[__EFMigrationsHistory] WHERE [MigrationId] = N'20261208102154_InitialOutbox'";
        Assert.Equal(1, (int?)await command.ExecuteScalarAsync());
        var probe = new Toptec.Notifications.Infrastructure.Persistence.NotificationSchemaProbe(database.ConnectionString);
        Assert.Equal(1, await probe.ReadVersionAsync(connection, CancellationToken.None));
        var store = new SqlServerNotificationOutboxStore(database.ConnectionString);
        var claim = Assert.Single(await store.ClaimAsync(1, TimeSpan.FromMinutes(2)));
        Assert.Equal(queued.NotificationId, claim.Envelope.Id);
        Assert.True(await store.MarkSentAsync(claim.Envelope.Id, claim.LockToken, "legacy-delivery"));
        Assert.Equal(NotificationOutboxStatus.Sent, Assert.Single(await database.ReadRowsAsync()).Status);
    }

    /// <summary>
    /// Proves concurrent migration execution is serialized, creates no legacy history, and remains repeatable.
    /// </summary>
    [SqlServerFact]
    public async Task Concurrent_migrations_create_one_schema_without_legacy_history()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await Task.WhenAll(database.MigrateAsync(), database.MigrateAsync());
        await database.MigrateAsync();
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT OBJECT_ID(N'notifications.__EFMigrationsHistory', N'U')";
        Assert.Equal(DBNull.Value, await command.ExecuteScalarAsync());
        var probe = new Toptec.Notifications.Infrastructure.Persistence.NotificationSchemaProbe(database.ConnectionString);
        Assert.Equal(1, await probe.ReadVersionAsync(connection, CancellationToken.None));
    }

    /// <summary>
    /// Ensures a partial schema or incompatible version fails closed instead of silently recreating or downgrading data.
    /// </summary>
    [SqlServerFact]
    public async Task Migration_rejects_partial_and_incompatible_schema()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.ExecuteAsync("EXEC(N'CREATE SCHEMA [notifications]'); CREATE TABLE [notifications].[OutboxMessages] ([Id] uniqueidentifier NOT NULL);");
        var partial = await Assert.ThrowsAsync<SqlException>(() => database.MigrateAsync());
        Assert.Equal(51013, partial.Number);
        await database.ExecuteAsync("DROP TABLE [notifications].[OutboxMessages]");
        await database.MigrateAsync();
        await database.ExecuteAsync("UPDATE [notifications].[SchemaVersions] SET [Version] = 2 WHERE [Component] = N'Toptec.Notifications'");
        var incompatible = await Assert.ThrowsAsync<SqlException>(() => database.MigrateAsync());
        Assert.Equal(51014, incompatible.Number);
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        var probe = new Toptec.Notifications.Infrastructure.Persistence.NotificationSchemaProbe(database.ConnectionString);
        Assert.Equal(2, await probe.ReadVersionAsync(connection, CancellationToken.None));
    }

    /// <summary>
    /// Ensures direct SQL transitions enforce source ownership and commit independently of ambient transactions.
    /// </summary>
    [SqlServerFact]
    public async Task Scoped_store_fences_foreign_source_and_ignores_ambient_transactions()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var publisher = CreatePublisher(database.ConnectionString);
        Assert.Equal(NotificationPublishStatus.Queued,
            (await publisher.PublishAsync(CreateMessage("scoped", "Scoped message"))).Status);
        var owner = new SqlServerNotificationOutboxStore(database.ConnectionString, null, "PersistenceIntegrationTests");
        var other = new SqlServerNotificationOutboxStore(database.ConnectionString, null, "Other");
        using (new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled))
        {
            Assert.Empty(await other.ClaimAsync(1, TimeSpan.FromMinutes(2)));
            var claim = Assert.Single(await owner.ClaimAsync(1, TimeSpan.FromMinutes(2)));
            var error = new NotificationErrorClassification("TEMP", NotificationErrorKind.Transient);
            Assert.False(await other.MarkSentAsync(claim.Envelope.Id, claim.LockToken));
            Assert.False(await other.ScheduleRetryAsync(claim.Envelope.Id, claim.LockToken, error, DateTimeOffset.UtcNow));
            Assert.False(await other.MoveToDeadLetterAsync(claim.Envelope.Id, claim.LockToken, error));
            Assert.True(await owner.MarkSentAsync(claim.Envelope.Id, claim.LockToken, "scoped-id"));
        }
        var row = Assert.Single(await database.ReadRowsAsync());
        Assert.Equal(NotificationOutboxStatus.Sent, row.Status);
        Assert.Equal("scoped-id", row.ProviderMessageId);
        Assert.NotNull(row.SentAt);
        Assert.Equal(row.SentAt, row.UpdatedAt);
    }

    /// <summary>
    /// Ensures migration rejects an existing transaction without rolling back caller work.
    /// </summary>
    /// <returns>A task completing after the caller transaction is verified and rolled back by the test.</returns>
    [SqlServerFact]
    public async Task Migration_rejects_ambient_sql_transaction_without_rolling_it_back()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SET XACT_ABORT ON; BEGIN TRANSACTION;";
        await command.ExecuteNonQueryAsync();
        command.CommandText = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "migrations", "V001__InitialOutbox.sql"));
        var error = await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        Assert.Contains("outside an existing transaction", error.Message);
        command.CommandText = "SELECT CAST(XACT_STATE() AS int)";
        Assert.Equal(1, (int?)await command.ExecuteScalarAsync());
        command.CommandText = "ROLLBACK TRANSACTION; SET IMPLICIT_TRANSACTIONS ON;";
        await command.ExecuteNonQueryAsync();
        command.CommandText = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "migrations", "V001__InitialOutbox.sql"));
        await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync());
        command.CommandText = "SET IMPLICIT_TRANSACTIONS OFF; SELECT @@TRANCOUNT;";
        Assert.Equal(0, (int?)await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Ensures a drifted unique index cannot silently suppress a write that is reported as queued.
    /// </summary>
    /// <returns>A task completing after migration and publisher fail closed.</returns>
    [SqlServerFact]
    public async Task Migration_and_publisher_reject_silent_duplicate_suppression()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        await database.ExecuteAsync("ALTER INDEX [UX_OutboxMessages_Idempotency] ON [notifications].[OutboxMessages] REBUILD WITH (IGNORE_DUP_KEY = ON)");
        var error = await Assert.ThrowsAsync<SqlException>(() => database.MigrateAsync());
        Assert.Equal(51017, error.Number);
        var publisher = CreatePublisher(database.ConnectionString);
        var message = CreateMessage("duplicate-suppression", "Test");
        Assert.Equal(NotificationPublishStatus.Queued, (await publisher.PublishAsync(message)).Status);
        Assert.Equal(NotificationPublishStatus.Failed, (await publisher.PublishAsync(message)).Status);
        Assert.Single(await database.ReadRowsAsync());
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
