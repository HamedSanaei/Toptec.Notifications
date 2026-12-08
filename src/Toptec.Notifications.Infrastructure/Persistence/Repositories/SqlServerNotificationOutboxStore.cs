using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.Serialization;
using Toptec.Notifications.Domain.ValueObjects;

namespace Toptec.Notifications.Infrastructure.Persistence.Repositories;

/// <summary>
/// Implements atomic SQL Server outbox claims and source-scoped fenced transitions.
/// </summary>
/// <remarks>
/// Claims use a short transaction with an exclusive application lock and row-lock hints, SQL UTC time and new tokens. Invalid payloads are dead-lettered inside the transaction. External delivery occurs after commit. Each operation owns a separate pooled, non-enlisted SQL connection; no ORM or shared connection is required.
/// </remarks>
public sealed class SqlServerNotificationOutboxStore : INotificationOutboxStore
{
    private static readonly EventId InvalidPayloadEvent = new(1700, "OutboxPayloadRejected");

    /// <summary>
    /// Atomic SQL claim statement with transaction-owned application lock, SQL UTC time, source filtering and fresh fencing tokens.
    /// </summary>
    /// <remarks>
    /// Changes must preserve concurrency safety under read-committed snapshot isolation and must not perform external I/O.
    /// </remarks>
    private const string ClaimSql = """
        SET NOCOUNT ON;

        DECLARE @LockResult int;
        EXEC @LockResult = sys.sp_getapplock
            @Resource = N'Toptec.Notifications.Outbox.Claim',
            @LockMode = 'Exclusive',
            @LockOwner = 'Transaction',
            @LockTimeout = 30000;

        IF @LockResult < 0
            THROW 51001, 'Could not acquire the Outbox claim lock.', 1;

        DECLARE @Now datetimeoffset(7) =
            TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
        DECLARE @LockedUntil datetimeoffset(7) =
            DATEADD(SECOND, @LeaseSeconds, @Now);

        ;WITH [Candidates] AS
        (
            SELECT TOP (@BatchSize) *
            FROM [notifications].[OutboxMessages]
                WITH (UPDLOCK, READPAST, ROWLOCK, READCOMMITTEDLOCK)
            WHERE
                (@SourceSystem IS NULL OR [SourceSystem] COLLATE Latin1_General_100_BIN2 = @SourceSystem)
                AND (
                    [Status] = @Pending
                    OR ([Status] = @RetryScheduled AND [NextAttemptAt] <= @Now)
                    OR ([Status] = @Processing AND [LockedUntil] <= @Now)
                )
            ORDER BY [CreatedAt], [Id]
        )
        UPDATE [Candidates]
        SET
            [Status] = @Processing,
            [AttemptCount] = [AttemptCount] + 1,
            [NextAttemptAt] = NULL,
            [LockedUntil] = @LockedUntil,
            [LockToken] = NEWID(),
            [UpdatedAt] = @Now
        OUTPUT
            INSERTED.[Id],
            INSERTED.[SourceSystem],
            INSERTED.[Channel],
            INSERTED.[Recipient],
            INSERTED.[Payload],
            INSERTED.[PayloadVersion],
            INSERTED.[IdempotencyKey],
            INSERTED.[CorrelationId],
            INSERTED.[AttemptCount],
            INSERTED.[LockToken],
            INSERTED.[LockedUntil],
            INSERTED.[CreatedAt],
            INSERTED.[PayloadHash];
        """;

    private readonly string _connectionString;
    private readonly string? _sourceSystem;
    private readonly ILogger<SqlServerNotificationOutboxStore> _logger;

    /// <summary>
    /// Creates an unfiltered store using a SQL Server connection string.
    /// </summary>
    /// <remarks>
    /// This overload can claim and update messages for every source. Use it only in trusted administration tools or isolated tests. Hosted workers should use the source-scoped overload.
    /// </remarks>
    /// <param name="connectionString">SQL Server connection string; credentials must be kept private.</param>
    /// <param name="logger">Optional structured logger.</param>
    /// <exception cref="ArgumentNullException">The connection string is null.</exception>
    /// <exception cref="ArgumentException">The connection string or supplied source name is invalid.</exception>
    public SqlServerNotificationOutboxStore(
        string connectionString,
        ILogger<SqlServerNotificationOutboxStore>? logger = null)
        : this(connectionString, logger, null)
    {
    }

    /// <summary>
    /// Creates a store using a SQL Server connection string and optional source filter.
    /// </summary>
    /// <remarks>
    /// The two-argument overload has no source filter and is for trusted tools or tests. Supply the consumer's exact SourceSystem for hosted processing.
    /// </remarks>
    /// <param name="connectionString">SQL Server connection string; credentials must be kept private.</param>
    /// <param name="logger">Optional structured logger.</param>
    /// <param name="sourceSystem">Exact source identity to restrict claims and updates, or null for unfiltered access.</param>
    /// <exception cref="ArgumentNullException">The connection string is null.</exception>
    /// <exception cref="ArgumentException">The connection string or supplied source name is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The source name exceeds 128 characters.</exception>
    public SqlServerNotificationOutboxStore(
        string connectionString,
        ILogger<SqlServerNotificationOutboxStore>? logger,
        string? sourceSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        _sourceSystem = sourceSystem is null ? null : new SourceSystem(sourceSystem).Value;
        if (_sourceSystem?.Length > 128)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceSystem), "SourceSystem cannot exceed 128 characters.");
        }
        _connectionString = new SqlConnectionStringBuilder(connectionString) { Enlist = false }.ConnectionString;
        _logger = logger ?? NullLogger<SqlServerNotificationOutboxStore>.Instance;
    }

    /// <summary>
    /// Atomically claims eligible rows, validates persisted hashes and reconstructs notification envelopes.
    /// </summary>
    /// <remarks>
    /// The batch size is 1 through 1000. Lease is rounded up to whole seconds and must fit Int32 seconds. Uses SQL UTC, serializes competing claim transactions, skips locked rows, and commits before returning. Invalid rows are dead-lettered; the result can be smaller than requested.
    /// </remarks>
    /// <param name="batchSize">Maximum number of messages to claim in this operation.</param>
    /// <param name="leaseDuration">Positive claim duration used to calculate the expiration.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the valid claimed messages with new tokens and incremented attempt counts.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The batch or lease is outside its supported range.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <exception cref="Microsoft.Data.SqlClient.SqlException">The database operation fails.</exception>
    /// <example>
    /// <code>
    /// var batch = await store.ClaimAsync(2, TimeSpan.FromMinutes(2), cancellationToken);
    /// </code>
    /// </example>
    public async Task<IReadOnlyList<ClaimedNotification>> ClaimAsync(
        int batchSize,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        if (batchSize is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(batchSize),
                "Batch size must be between 1 and 1000.");
        }

        if (leaseDuration <= TimeSpan.Zero
            || leaseDuration.TotalSeconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration),
                "Lease duration must be positive and fit in an Int32 number of seconds.");
        }

        var leaseSeconds = Math.Max(1, (int)Math.Ceiling(leaseDuration.TotalSeconds));
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        DbTransaction? transaction = null;

        try
        {
            transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            await using DbCommand command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = ClaimSql;
            command.CommandTimeout = 30;

            AddParameter(command, "@SourceSystem", DbType.String, (object?)_sourceSystem ?? DBNull.Value, 128);
            AddParameter(command, "@BatchSize", DbType.Int32, batchSize);
            AddParameter(command, "@LeaseSeconds", DbType.Int32, leaseSeconds);
            AddParameter(command, "@Pending", DbType.Byte, (byte)NotificationOutboxStatus.Pending);
            AddParameter(command, "@Processing", DbType.Byte, (byte)NotificationOutboxStatus.Processing);
            AddParameter(command, "@RetryScheduled", DbType.Byte, (byte)NotificationOutboxStatus.RetryScheduled);

            var claimed = new List<ClaimedNotification>(batchSize);
            var rows = new List<ClaimedOutboxRow>(batchSize);
            var rejectedPayloads = new List<RejectedPayload>();

            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    rows.Add(new ClaimedOutboxRow(
                        reader.GetGuid(0),
                        reader.GetString(1),
                        (NotificationChannel)reader.GetByte(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        reader.GetString(4),
                        reader.GetInt32(5),
                        reader.GetString(6),
                        reader.IsDBNull(7) ? null : reader.GetString(7),
                        reader.GetInt32(8),
                        reader.GetGuid(9),
                        reader.GetFieldValue<DateTimeOffset>(10),
                        reader.GetFieldValue<DateTimeOffset>(11),
                        reader.GetString(12).TrimEnd()));
                }
            }

            foreach (var row in rows)
            {
                var actualPayloadHash = Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(row.Payload)));

                if (!string.Equals(
                    row.PayloadHash,
                    actualPayloadHash,
                    StringComparison.Ordinal))
                {
                    await MoveInvalidPayloadToDeadLetterAsync(
                        connection,
                        transaction,
                        row.Id,
                        row.LockToken,
                        "PAYLOAD_HASH_MISMATCH",
                        cancellationToken);

                    rejectedPayloads.Add(new RejectedPayload(
                        row.Id,
                        "PAYLOAD_HASH_MISMATCH",
                        null));
                    continue;
                }

                try
                {
                    var content = NotificationPayloadSerializer.DeserializeContent(
                        row.Payload,
                        row.PayloadVersion,
                        row.Recipient,
                        row.CorrelationId);

                    var envelope = NotificationEnvelope.Restore(
                        new NotificationMessage
                        {
                            Channel = row.Channel,
                            Content = content,
                            IdempotencyKey = row.IdempotencyKey,
                            Recipient = row.Recipient,
                            CorrelationId = row.CorrelationId
                        },
                        new SourceSystem(row.SourceSystem),
                        new PayloadVersion(row.PayloadVersion),
                        row.CreatedAt,
                        row.Id);

                    claimed.Add(new ClaimedNotification(
                        envelope,
                        row.AttemptCount,
                        row.LockToken,
                        row.LockedUntil));
                }
                catch (Exception exception) when (
                    exception is InvalidDataException
                        or NotSupportedException
                        or ArgumentException)
                {
                    await MoveInvalidPayloadToDeadLetterAsync(
                        connection,
                        transaction,
                        row.Id,
                        row.LockToken,
                        "PAYLOAD_INVALID",
                        cancellationToken);

                    rejectedPayloads.Add(new RejectedPayload(
                        row.Id,
                        "PAYLOAD_INVALID",
                        exception.GetType().FullName));
                }
            }

            await transaction.CommitAsync(cancellationToken);

            foreach (var rejectedPayload in rejectedPayloads)
            {
                LogPayloadRejected(
                    rejectedPayload.NotificationId,
                    rejectedPayload.ErrorCode,
                    rejectedPayload.ExceptionType);
            }

            return claimed;
        }
        catch
        {
            if (transaction is not null)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch (Exception rollbackError)
                {
                    // A broken connection can make rollback fail; preserve the original error.
                    _logger.LogWarning(new EventId(1701, "OutboxRollbackFailed"),
                        "Outbox claim rollback failed. {ExceptionType}", rollbackError.GetType().Name);
                }
            }

            throw;
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }

        }
    }

    /// <summary>
    /// Sets Sent, records acknowledgement metadata, clears the lease and clears prior failure metadata.
    /// </summary>
    /// <remarks>
    /// Requires matching source (if configured), Processing status, current token and unexpired SQL lease. Provider identifier is optional and limited to 256 characters.
    /// </remarks>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="providerMessageId">Optional nonblank provider-assigned message identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true only when one row was updated.</returns>
    /// <exception cref="ArgumentException">An identifier or token is empty, or a supplied provider identifier is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The provider identifier is too long.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.MarkSentAsync(claim.Envelope.Id, claim.LockToken, "42", cancellationToken);
    /// </code>
    /// </example>
    public async Task<bool> MarkSentAsync(
        Guid notificationId,
        Guid lockToken,
        string? providerMessageId = null,
        CancellationToken cancellationToken = default)
    {
        ValidateLock(notificationId, lockToken);

        if (providerMessageId is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);
            providerMessageId = providerMessageId.Trim();

            if (providerMessageId.Length > 256)
            {
                throw new ArgumentOutOfRangeException(nameof(providerMessageId));
            }
        }

        return await TransitionAsync(notificationId, lockToken, NotificationOutboxStatus.Sent,
            null, null, providerMessageId, cancellationToken);
    }

    /// <summary>
    /// Stores a transient failure and its next eligible attempt time, then releases the claim.
    /// </summary>
    /// <remarks>
    /// Requires matching source, Processing status, current token and unexpired lease. Error codes must fit 128 characters; raw provider exception details are not stored.
    /// </remarks>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <param name="nextAttemptAt">Nondefault time at which the message becomes eligible for retry.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true only when one row was updated.</returns>
    /// <exception cref="ArgumentException">The token, identifier or error kind is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The error code or scheduled timestamp is invalid.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.ScheduleRetryAsync(claim.Envelope.Id, claim.LockToken, error, DateTimeOffset.UtcNow.AddMinutes(1), cancellationToken);
    /// </code>
    /// </example>
    public async Task<bool> ScheduleRetryAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        DateTimeOffset nextAttemptAt,
        CancellationToken cancellationToken = default)
    {
        ValidateLock(notificationId, lockToken);
        ArgumentNullException.ThrowIfNull(error);
        ValidateErrorCodeLength(error);

        if (error.Kind != NotificationErrorKind.Transient)
        {
            throw new ArgumentException(
                "Only transient errors can be scheduled for retry.",
                nameof(error));
        }

        if (nextAttemptAt == default)
        {
            throw new ArgumentOutOfRangeException(nameof(nextAttemptAt));
        }

        return await TransitionAsync(notificationId, lockToken, NotificationOutboxStatus.RetryScheduled,
            nextAttemptAt.ToUniversalTime(), error.ErrorCode, null, cancellationToken);
    }

    /// <summary>
    /// Records a terminal or exhausted failure and clears claim and retry metadata.
    /// </summary>
    /// <remarks>
    /// Requires matching source, Processing status, current token and unexpired lease. A transient classification may be terminal when attempts are exhausted.
    /// </remarks>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding true only when one row was updated.</returns>
    /// <exception cref="ArgumentException">An identifier or token is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The error code exceeds the storage limit.</exception>
    /// <exception cref="OperationCanceledException">The operation is canceled.</exception>
    /// <example>
    /// <code>
    /// bool saved = await store.MoveToDeadLetterAsync(claim.Envelope.Id, claim.LockToken, error, cancellationToken);
    /// </code>
    /// </example>
    public async Task<bool> MoveToDeadLetterAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        CancellationToken cancellationToken = default)
    {
        ValidateLock(notificationId, lockToken);
        ArgumentNullException.ThrowIfNull(error);
        ValidateErrorCodeLength(error);

        return await TransitionAsync(notificationId, lockToken, NotificationOutboxStatus.DeadLetter,
            null, error.ErrorCode, null, cancellationToken);
    }

    /// <summary>
    /// Performs a single atomic, source-scoped transition using the SQL Server clock.
    /// </summary>
    /// <remarks>
    /// The WHERE predicate fences expired or replaced claims. OUTPUT INTO captures only
    /// the target row, independently of SET NOCOUNT or row counts emitted by triggers.
    /// Each operation owns a non-enlisted connection; no transaction spans provider I/O.
    /// </remarks>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Current claim fencing token.</param>
    /// <param name="status">Target lifecycle state: Sent, RetryScheduled or DeadLetter.</param>
    /// <param name="nextAttemptAt">UTC retry eligibility time, or null for a terminal state.</param>
    /// <param name="errorCode">Safe failure code, or null for success.</param>
    /// <param name="providerMessageId">Optional provider identifier for a successful delivery.</param>
    /// <param name="cancellationToken">Token used to cancel connection and command I/O.</param>
    /// <returns>A task yielding true if exactly one currently owned row was updated.</returns>
    private async Task<bool> TransitionAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationOutboxStatus status,
        DateTimeOffset? nextAttemptAt,
        string? errorCode,
        string? providerMessageId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = """
            SET NOCOUNT ON;
            DECLARE @Updated TABLE ([Id] uniqueidentifier NOT NULL);
            DECLARE @Now datetimeoffset(7) = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
            UPDATE [notifications].[OutboxMessages]
            SET [Status] = @Status,
                [NextAttemptAt] = @NextAttemptAt,
                [LockedUntil] = NULL,
                [LockToken] = NULL,
                [UpdatedAt] = @Now,
                [SentAt] = CASE WHEN @Status = @Sent
                    THEN @Now ELSE [SentAt] END,
                [ProviderMessageId] = CASE WHEN @Status = @Sent
                    THEN @ProviderMessageId ELSE [ProviderMessageId] END,
                [LastErrorCode] = @ErrorCode,
                [LastError] = NULL
            OUTPUT INSERTED.[Id] INTO @Updated
            WHERE [Id] = @Id
                AND (@SourceSystem IS NULL OR [SourceSystem] COLLATE Latin1_General_100_BIN2 = @SourceSystem)
                AND [Status] = @Processing
                AND [LockToken] = @LockToken
                AND [LockedUntil] > TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');
            SELECT COUNT(*) FROM @Updated;
            """;
        AddParameter(command, "@Id", DbType.Guid, notificationId);
        AddParameter(command, "@LockToken", DbType.Guid, lockToken);
        AddParameter(command, "@SourceSystem", DbType.String, (object?)_sourceSystem ?? DBNull.Value, 128);
        AddParameter(command, "@Processing", DbType.Byte, (byte)NotificationOutboxStatus.Processing);
        AddParameter(command, "@Sent", DbType.Byte, (byte)NotificationOutboxStatus.Sent);
        AddParameter(command, "@Status", DbType.Byte, (byte)status);
        AddParameter(command, "@NextAttemptAt", DbType.DateTimeOffset, (object?)nextAttemptAt ?? DBNull.Value);
        AddParameter(command, "@ErrorCode", DbType.String, (object?)errorCode ?? DBNull.Value, 128);
        AddParameter(command, "@ProviderMessageId", DbType.String, (object?)providerMessageId ?? DBNull.Value, 256);
        return (int?)await command.ExecuteScalarAsync(cancellationToken) == 1;
    }

    /// <summary>
    /// Dead-letters an invalid row within the still-open claim transaction.
    /// </summary>
    /// <remarks>
    /// The row is already owned and locked by the same transaction. Failure to update exactly one row aborts the transaction.
    /// </remarks>
    /// <param name="connection">Open database connection used by the command.</param>
    /// <param name="transaction">Active transaction that owns the current claim.</param>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
    /// <exception cref="InvalidOperationException">The expected claimed row was not updated.</exception>
    private static async Task MoveInvalidPayloadToDeadLetterAsync(
        DbConnection connection,
        DbTransaction transaction,
        Guid notificationId,
        Guid lockToken,
        string errorCode,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SET NOCOUNT ON;
            DECLARE @Updated TABLE ([Id] uniqueidentifier NOT NULL);
            UPDATE [notifications].[OutboxMessages]
            SET
                [Status] = @DeadLetter,
                [NextAttemptAt] = NULL,
                [LockedUntil] = NULL,
                [LockToken] = NULL,
                [UpdatedAt] = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'),
                [LastErrorCode] = @ErrorCode,
                [LastError] = NULL
            OUTPUT INSERTED.[Id] INTO @Updated
            WHERE
                [Id] = @Id
                AND [Status] = @Processing
                AND [LockToken] = @LockToken;
            SELECT COUNT(*) FROM @Updated;
            """;

        AddParameter(command, "@DeadLetter", DbType.Byte, (byte)NotificationOutboxStatus.DeadLetter);
        AddParameter(command, "@ErrorCode", DbType.String, errorCode, 128);
        AddParameter(command, "@Id", DbType.Guid, notificationId);
        AddParameter(command, "@Processing", DbType.Byte, (byte)NotificationOutboxStatus.Processing);
        AddParameter(command, "@LockToken", DbType.Guid, lockToken);

        var updated = await command.ExecuteScalarAsync(cancellationToken);

        if (updated is not int count || count != 1)
        {
            throw new InvalidOperationException(
                "An invalid Outbox payload could not be moved to DeadLetter.");
        }
    }

    /// <summary>
    /// Logs only the identifier, stable error code and optional exception type after the claim transaction commits.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    /// <param name="exceptionType">Optional safe exception type name, not the exception message.</param>
    private void LogPayloadRejected(
        Guid notificationId,
        string errorCode,
        string? exceptionType = null)
    {
        _logger.LogWarning(
            InvalidPayloadEvent,
            "Outbox message was moved to DeadLetter because its persisted payload failed validation. {NotificationId} {ErrorCode} {ExceptionType}",
            notificationId,
            errorCode,
            exceptionType);
    }

    /// <summary>
    /// Captures the raw OUTPUT columns from the atomic claim before hash and domain validation.
    /// </summary>
    /// <param name="Id">Nonempty notification identifier; when optional, null requests generation.</param>
    /// <param name="SourceSystem">Configured consumer identity; must be stable across replicas.</param>
    /// <param name="Channel">Logical destination channel.</param>
    /// <param name="Recipient">Optional explicit recipient; null permits provider default routing.</param>
    /// <param name="Payload">Serialized JSON notification payload.</param>
    /// <param name="PayloadVersion">Persisted payload schema version.</param>
    /// <param name="IdempotencyKey">Stable business-event key within the source and channel.</param>
    /// <param name="CorrelationId">Optional nonsecret operation correlation identifier.</param>
    /// <param name="AttemptCount">Positive number of claims, including the current claim.</param>
    /// <param name="LockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <param name="LockedUntil">Nondefault claim expiration timestamp in UTC.</param>
    /// <param name="CreatedAt">Creation timestamp to normalize to UTC; must not be default.</param>
    /// <param name="PayloadHash">Uppercase hexadecimal SHA-256 hash of the UTF-8 payload.</param>
    private sealed record ClaimedOutboxRow(
        Guid Id,
        string SourceSystem,
        NotificationChannel Channel,
        string? Recipient,
        string Payload,
        int PayloadVersion,
        string IdempotencyKey,
        string? CorrelationId,
        int AttemptCount,
        Guid LockToken,
        DateTimeOffset LockedUntil,
        DateTimeOffset CreatedAt,
        string PayloadHash);

    /// <summary>
    /// Captures safe rejection metadata for logging after a successful transaction commit.
    /// </summary>
    /// <param name="NotificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="ErrorCode">Stable machine-readable error code; do not include sensitive data.</param>
    /// <param name="ExceptionType">Optional safe exception type name, not the exception message.</param>
    private sealed record RejectedPayload(
        Guid NotificationId,
        string ErrorCode,
        string? ExceptionType);

    /// <summary>
    /// Adds an explicitly typed database parameter to a command.
    /// </summary>
    /// <remarks>
    /// Pass DBNull.Value for SQL null; never concatenate untrusted input into SQL.
    /// </remarks>
    /// <param name="command">Database command receiving the parameter.</param>
    /// <param name="name">Name of the SQL command parameter.</param>
    /// <param name="type">Database type of the SQL parameter.</param>
    /// <param name="value">Parameter value, using DBNull.Value to represent SQL null.</param>
    /// <param name="size">Optional declared SQL string length; zero leaves provider inference enabled.</param>
    private static void AddParameter(
        DbCommand command,
        string name,
        DbType type,
        object value,
        int size = 0)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        if (size > 0) parameter.Size = size;
        command.Parameters.Add(parameter);
    }

    /// <summary>
    /// Validates the error code against the nvarchar(128) storage limit.
    /// </summary>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <exception cref="ArgumentOutOfRangeException">The error code exceeds 128 characters.</exception>
    private static void ValidateErrorCodeLength(NotificationErrorClassification error)
    {
        if (error.ErrorCode.Length > 128)
        {
            throw new ArgumentOutOfRangeException(
                nameof(error),
                "Notification error codes cannot exceed 128 characters.");
        }
    }

    /// <summary>
    /// Rejects empty notification identifiers and fencing tokens.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="lockToken">Nonempty token identifying ownership of the current claim.</param>
    /// <exception cref="ArgumentException">Either identifier is empty.</exception>
    private static void ValidateLock(Guid notificationId, Guid lockToken)
    {
        if (notificationId == Guid.Empty)
        {
            throw new ArgumentException(
                "Notification identifier cannot be empty.",
                nameof(notificationId));
        }

        if (lockToken == Guid.Empty)
        {
            throw new ArgumentException("Lock token cannot be empty.", nameof(lockToken));
        }
    }
}
