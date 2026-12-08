using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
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
/// SQL Server Outbox store. Claims are performed by one atomic UPDATE statement;
/// every subsequent state change is fenced by the current LockToken.
/// </summary>
public sealed class SqlServerNotificationOutboxStore : INotificationOutboxStore
{
    private static readonly EventId InvalidPayloadEvent = new(1700, "OutboxPayloadRejected");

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

    private readonly NotificationsDbContext _dbContext;
    private readonly string? _sourceSystem;
    private readonly ILogger<SqlServerNotificationOutboxStore> _logger;

    public SqlServerNotificationOutboxStore(
        NotificationsDbContext dbContext,
        ILogger<SqlServerNotificationOutboxStore>? logger = null)
        : this(dbContext, logger, null)
    {
    }

    public SqlServerNotificationOutboxStore(
        NotificationsDbContext dbContext,
        ILogger<SqlServerNotificationOutboxStore>? logger,
        string? sourceSystem)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        _sourceSystem = sourceSystem is null ? null : new SourceSystem(sourceSystem).Value;
        _dbContext = dbContext;
        _logger = logger ?? NullLogger<SqlServerNotificationOutboxStore>.Instance;
    }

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
        var connection = _dbContext.Database.GetDbConnection();
        var closeConnection = connection.State != ConnectionState.Open;

        if (closeConnection)
        {
            await connection.OpenAsync(cancellationToken);
        }

        DbTransaction? transaction = null;

        try
        {
            transaction = await connection.BeginTransactionAsync(cancellationToken);

            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = ClaimSql;
            command.CommandTimeout = 30;

            AddParameter(command, "@SourceSystem", DbType.String, (object?)_sourceSystem ?? DBNull.Value);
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

            if (closeConnection)
            {
                await connection.CloseAsync();
            }
        }
    }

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

        var now = DateTimeOffset.UtcNow;

        var updated = await _dbContext.OutboxMessages
            .Where(message =>
                message.Id == notificationId
                && (_sourceSystem == null || EF.Functions.Collate(message.SourceSystem, "Latin1_General_100_BIN2") == _sourceSystem)
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken
                && message.LockedUntil > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, NotificationOutboxStatus.Sent)
                    .SetProperty(message => message.SentAt, (DateTimeOffset?)now)
                    .SetProperty(message => message.UpdatedAt, now)
                    .SetProperty(message => message.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(message => message.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(message => message.LockToken, (Guid?)null)
                    .SetProperty(message => message.ProviderMessageId, providerMessageId)
                    .SetProperty(message => message.LastErrorCode, (string?)null)
                    .SetProperty(message => message.LastError, (string?)null),
                cancellationToken);

        return updated == 1;
    }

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

        var now = DateTimeOffset.UtcNow;

        var updated = await _dbContext.OutboxMessages
            .Where(message =>
                message.Id == notificationId
                && (_sourceSystem == null || EF.Functions.Collate(message.SourceSystem, "Latin1_General_100_BIN2") == _sourceSystem)
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken
                && message.LockedUntil > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, NotificationOutboxStatus.RetryScheduled)
                    .SetProperty(message => message.NextAttemptAt, (DateTimeOffset?)nextAttemptAt.ToUniversalTime())
                    .SetProperty(message => message.UpdatedAt, now)
                    .SetProperty(message => message.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(message => message.LockToken, (Guid?)null)
                    .SetProperty(message => message.LastErrorCode, error.ErrorCode)
                    .SetProperty(message => message.LastError, (string?)null),
                cancellationToken);

        return updated == 1;
    }

    public async Task<bool> MoveToDeadLetterAsync(
        Guid notificationId,
        Guid lockToken,
        NotificationErrorClassification error,
        CancellationToken cancellationToken = default)
    {
        ValidateLock(notificationId, lockToken);
        ArgumentNullException.ThrowIfNull(error);
        ValidateErrorCodeLength(error);

        var now = DateTimeOffset.UtcNow;

        var updated = await _dbContext.OutboxMessages
            .Where(message =>
                message.Id == notificationId
                && (_sourceSystem == null || EF.Functions.Collate(message.SourceSystem, "Latin1_General_100_BIN2") == _sourceSystem)
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken
                && message.LockedUntil > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(message => message.Status, NotificationOutboxStatus.DeadLetter)
                    .SetProperty(message => message.NextAttemptAt, (DateTimeOffset?)null)
                    .SetProperty(message => message.UpdatedAt, now)
                    .SetProperty(message => message.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(message => message.LockToken, (Guid?)null)
                    .SetProperty(message => message.LastErrorCode, error.ErrorCode)
                    .SetProperty(message => message.LastError, (string?)null),
                cancellationToken);

        return updated == 1;
    }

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
            UPDATE [notifications].[OutboxMessages]
            SET
                [Status] = @DeadLetter,
                [NextAttemptAt] = NULL,
                [LockedUntil] = NULL,
                [LockToken] = NULL,
                [UpdatedAt] = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'),
                [LastErrorCode] = @ErrorCode,
                [LastError] = NULL
            WHERE
                [Id] = @Id
                AND [Status] = @Processing
                AND [LockToken] = @LockToken;
            """;

        AddParameter(command, "@DeadLetter", DbType.Byte, (byte)NotificationOutboxStatus.DeadLetter);
        AddParameter(command, "@ErrorCode", DbType.String, errorCode);
        AddParameter(command, "@Id", DbType.Guid, notificationId);
        AddParameter(command, "@Processing", DbType.Byte, (byte)NotificationOutboxStatus.Processing);
        AddParameter(command, "@LockToken", DbType.Guid, lockToken);

        var updated = await command.ExecuteNonQueryAsync(cancellationToken);

        if (updated != 1)
        {
            throw new InvalidOperationException(
                "An invalid Outbox payload could not be moved to DeadLetter.");
        }
    }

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

    private sealed record RejectedPayload(
        Guid NotificationId,
        string ErrorCode,
        string? ExceptionType);

    private static void AddParameter(
        DbCommand command,
        string name,
        DbType type,
        object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static void ValidateErrorCodeLength(NotificationErrorClassification error)
    {
        if (error.ErrorCode.Length > 128)
        {
            throw new ArgumentOutOfRangeException(
                nameof(error),
                "Notification error codes cannot exceed 128 characters.");
        }
    }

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
