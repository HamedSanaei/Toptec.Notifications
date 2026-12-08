using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Serialization;
using Toptec.Notifications.Domain.ValueObjects;

namespace Toptec.Notifications.ClientSdk.Publishing;

/// <summary>
/// Writes notification requests using a dedicated, non-enlisted SQL connection.
/// This component deliberately does not retry or recover failed writes.
/// </summary>
public sealed class SqlNotificationPublisher : INotificationPublisher
{
    private static readonly EventId QueuedEvent = new(1600, "OutboxPublishQueued");
    private static readonly EventId AlreadyExistsEvent = new(1601, "OutboxPublishAlreadyExists");
    private static readonly EventId FailedEvent = new(1602, "OutboxPublishFailed");
    private static readonly EventId ConflictEvent = new(1603, "OutboxIdempotencyConflict");

    private const string InsertSql = """
        INSERT INTO [notifications].[OutboxMessages]
        (
            [Id], [SourceSystem], [Channel], [Recipient], [Payload],
            [PayloadVersion], [PayloadHash], [IdempotencyKey], [CorrelationId],
            [Status], [AttemptCount], [CreatedAt], [UpdatedAt]
        )
        VALUES
        (
            @Id, @SourceSystem, @Channel, @Recipient, @Payload,
            @PayloadVersion, @PayloadHash, @IdempotencyKey, @CorrelationId,
            @Status, 0, @CreatedAt, @CreatedAt
        );
        """;

    private const string FindExistingSql = """
        SELECT TOP (1) [Id], [PayloadHash]
        FROM [notifications].[OutboxMessages]
        WHERE [SourceSystem] COLLATE Latin1_General_100_BIN2 = @SourceSystem
          AND [Channel] = @Channel
          AND [IdempotencyKey] = @IdempotencyKey;
        """;

    private readonly string _connectionString;
    private readonly string _sourceSystem;
    private readonly int _commandTimeoutSeconds;
    private readonly TimeSpan _enqueueTimeout;
    private readonly ILogger<SqlNotificationPublisher> _logger;

    public SqlNotificationPublisher(
        NotificationsOptions options,
        ILogger<SqlNotificationPublisher>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(options);


        options.Validate();

        _enqueueTimeout = options.Enqueue.Timeout;
        _commandTimeoutSeconds = Math.Max(
            1,
            (int)Math.Ceiling(options.Enqueue.Timeout.TotalSeconds));

        var connectionStringBuilder =
            new SqlConnectionStringBuilder(options.ConnectionString)
            {
                Enlist = false,
                ConnectTimeout = _commandTimeoutSeconds
            };

        _connectionString = connectionStringBuilder.ConnectionString;
        _sourceSystem = options.SourceSystem;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<SqlNotificationPublisher>.Instance;
    }

    public async Task<NotificationPublishResult> PublishAsync(
        NotificationMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var envelope = NotificationEnvelope.Create(
            message,
            new SourceSystem(_sourceSystem),
            DateTimeOffset.UtcNow);

        ValidateStorageLengths(envelope);

        var payload = NotificationPayloadSerializer.Serialize(envelope);
        var payloadHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(payload)));

        cancellationToken.ThrowIfCancellationRequested();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budget.CancelAfter(_enqueueTimeout);
        var writeToken = budget.Token;
        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(writeToken);

            try
            {
                await InsertAsync(
                    connection,
                    envelope,
                    payload,
                    payloadHash,
                    writeToken);

                _logger.LogInformation(
                    QueuedEvent,
                    "Notification request queued. {NotificationId} {SourceSystem} {Channel} {CorrelationId}",
                    envelope.Id,
                    envelope.SourceSystem.Value,
                    envelope.Channel,
                    envelope.CorrelationId?.Value);

                return NotificationPublishResult.Queued(envelope.Id);
            }
            catch (SqlException exception) when (IsUniqueConstraintViolation(exception))
            {
                var existing = await FindExistingAsync(
                    connection,
                    envelope,
                    writeToken);

                if (existing is null)
                {
                    throw;
                }

                if (string.Equals(existing.Value.PayloadHash, payloadHash, StringComparison.Ordinal))
                {
                    _logger.LogInformation(
                        AlreadyExistsEvent,
                        "Notification request already exists. {NotificationId} {SourceSystem} {Channel}",
                        existing.Value.Id,
                        envelope.SourceSystem.Value,
                        envelope.Channel);

                    return NotificationPublishResult.AlreadyExists(existing.Value.Id);
                }

                _logger.LogWarning(
                    ConflictEvent,
                    "Notification idempotency conflict. {NotificationId} {SourceSystem} {Channel}",
                    existing.Value.Id,
                    envelope.SourceSystem.Value,
                    envelope.Channel);

                return NotificationPublishResult.IdempotencyConflict(existing.Value.Id);
            }
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                FailedEvent,
                "Outbox publish failed. {SourceSystem} {Channel} {ErrorCode} {ExceptionType}",
                envelope.SourceSystem.Value,
                envelope.Channel,
                "OUTBOX_WRITE_FAILED",
                exception.GetType().FullName);

            return NotificationPublishResult.Failed("OUTBOX_WRITE_FAILED");
        }
    }

    private async Task InsertAsync(
        SqlConnection connection,
        NotificationEnvelope envelope,
        string payload,
        string payloadHash,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = InsertSql;
        command.CommandTimeout = _commandTimeoutSeconds;

        command.Parameters.Add("@Id", SqlDbType.UniqueIdentifier).Value = envelope.Id;
        command.Parameters.Add("@SourceSystem", SqlDbType.NVarChar, 128).Value =
            envelope.SourceSystem.Value;
        command.Parameters.Add("@Channel", SqlDbType.TinyInt).Value = (byte)envelope.Channel;
        command.Parameters.Add("@Recipient", SqlDbType.NVarChar, 512).Value =
            (object?)envelope.Recipient?.Value ?? DBNull.Value;
        command.Parameters.Add("@Payload", SqlDbType.NVarChar, -1).Value = payload;
        command.Parameters.Add("@PayloadVersion", SqlDbType.Int).Value =
            envelope.PayloadVersion.Value;
        command.Parameters.Add("@PayloadHash", SqlDbType.Char, 64).Value = payloadHash;
        command.Parameters.Add("@IdempotencyKey", SqlDbType.NVarChar, 256).Value =
            envelope.IdempotencyKey.Value;
        command.Parameters.Add("@CorrelationId", SqlDbType.NVarChar, 128).Value =
            (object?)envelope.CorrelationId?.Value ?? DBNull.Value;
        command.Parameters.Add("@Status", SqlDbType.TinyInt).Value = 1;
        command.Parameters.Add("@CreatedAt", SqlDbType.DateTimeOffset).Value =
            envelope.CreatedAt;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<(Guid Id, string PayloadHash)?> FindExistingAsync(
        SqlConnection connection,
        NotificationEnvelope envelope,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = FindExistingSql;
        command.CommandTimeout = _commandTimeoutSeconds;

        command.Parameters.Add("@SourceSystem", SqlDbType.NVarChar, 128).Value =
            envelope.SourceSystem.Value;
        command.Parameters.Add("@Channel", SqlDbType.TinyInt).Value = (byte)envelope.Channel;
        command.Parameters.Add("@IdempotencyKey", SqlDbType.NVarChar, 256).Value =
            envelope.IdempotencyKey.Value;

        await using var reader = await command.ExecuteReaderAsync(
            CommandBehavior.SingleRow,
            cancellationToken);

        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (reader.GetGuid(0), reader.GetString(1).Trim());
    }

    private static bool IsUniqueConstraintViolation(SqlException exception)
    {
        return exception.Number is 2601 or 2627;
    }

    private static void ValidateStorageLengths(
        Toptec.Notifications.Domain.Entities.NotificationEnvelope envelope)
    {
        if (envelope.IdempotencyKey.Value.Length > 256)
        {
            throw new ArgumentOutOfRangeException(
                nameof(envelope),
                "IdempotencyKey cannot exceed 256 characters.");
        }

        if (envelope.Recipient?.Value.Length > 512)
        {
            throw new ArgumentOutOfRangeException(
                nameof(envelope),
                "Recipient cannot exceed 512 characters.");
        }

        if (envelope.CorrelationId?.Value.Length > 128)
        {
            throw new ArgumentOutOfRangeException(
                nameof(envelope),
                "CorrelationId cannot exceed 128 characters.");
        }
    }
}
