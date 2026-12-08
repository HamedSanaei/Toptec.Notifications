using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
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
                [Status] = @Pending
                OR ([Status] = @RetryScheduled AND [NextAttemptAt] <= @Now)
                OR ([Status] = @Processing AND [LockedUntil] <= @Now)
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
            INSERTED.[CreatedAt];
        """;

    private readonly NotificationsDbContext _dbContext;

    public SqlServerNotificationOutboxStore(NotificationsDbContext dbContext)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        _dbContext = dbContext;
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

            AddParameter(command, "@BatchSize", DbType.Int32, batchSize);
            AddParameter(command, "@LeaseSeconds", DbType.Int32, leaseSeconds);
            AddParameter(command, "@Pending", DbType.Byte, (byte)NotificationOutboxStatus.Pending);
            AddParameter(command, "@Processing", DbType.Byte, (byte)NotificationOutboxStatus.Processing);
            AddParameter(command, "@RetryScheduled", DbType.Byte, (byte)NotificationOutboxStatus.RetryScheduled);

            var claimed = new List<ClaimedNotification>(batchSize);

            await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    var id = reader.GetGuid(0);
                    var sourceSystem = reader.GetString(1);
                    var channel = (NotificationChannel)reader.GetByte(2);
                    var recipient = reader.IsDBNull(3) ? null : reader.GetString(3);
                    var payload = reader.GetString(4);
                    var payloadVersion = reader.GetInt32(5);
                    var idempotencyKey = reader.GetString(6);
                    var correlationId = reader.IsDBNull(7) ? null : reader.GetString(7);
                    var attemptCount = reader.GetInt32(8);
                    var lockToken = reader.GetGuid(9);
                    var lockedUntil = reader.GetFieldValue<DateTimeOffset>(10);
                    var createdAt = reader.GetFieldValue<DateTimeOffset>(11);

                    var content = NotificationPayloadSerializer.DeserializeContent(
                        payload,
                        payloadVersion,
                        recipient,
                        correlationId);

                    var envelope = NotificationEnvelope.Create(
                        new NotificationMessage
                        {
                            Channel = channel,
                            Content = content,
                            IdempotencyKey = idempotencyKey,
                            Recipient = recipient,
                            CorrelationId = correlationId
                        },
                        new SourceSystem(sourceSystem),
                        createdAt,
                        id);

                    claimed.Add(new ClaimedNotification(
                        envelope,
                        attemptCount,
                        lockToken,
                        lockedUntil));
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return claimed;
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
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
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken)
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
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken)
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

        var now = DateTimeOffset.UtcNow;

        var updated = await _dbContext.OutboxMessages
            .Where(message =>
                message.Id == notificationId
                && message.Status == NotificationOutboxStatus.Processing
                && message.LockToken == lockToken)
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
