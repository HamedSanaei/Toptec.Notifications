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
/// Implements the ClientSdk write boundary using parameterized ADO.NET commands.
/// </summary>
/// <remarks>
/// Uses a separate non-enlisted connection, a shared I/O cancellation budget and no automatic write retry. Successful enqueue is independent of the consumer transaction and does not imply delivery.
/// </remarks>
public sealed class SqlNotificationPublisher : INotificationPublisher
{
    private static readonly EventId QueuedEvent = new(1600, "OutboxPublishQueued");
    private static readonly EventId AlreadyExistsEvent = new(1601, "OutboxPublishAlreadyExists");
    private static readonly EventId FailedEvent = new(1602, "OutboxPublishFailed");
    private static readonly EventId ConflictEvent = new(1603, "OutboxIdempotencyConflict");

    /// <summary>
    /// Parameterized insert of a new Pending notification; keep its columns, types and status synchronized with the SQL migration.
    /// </summary>
    private const string InsertSql = """
        SET NOCOUNT ON;
        DECLARE @Inserted TABLE ([Id] uniqueidentifier NOT NULL);
        INSERT INTO [notifications].[OutboxMessages]
        (
            [Id], [SourceSystem], [Channel], [Recipient], [Payload],
            [PayloadVersion], [PayloadHash], [IdempotencyKey], [CorrelationId],
            [Status], [AttemptCount], [CreatedAt], [UpdatedAt]
        )
        OUTPUT INSERTED.[Id] INTO @Inserted
        VALUES
        (
            @Id, @SourceSystem, @Channel, @Recipient, @Payload,
            @PayloadVersion, @PayloadHash, @IdempotencyKey, @CorrelationId,
            @Status, 0, @CreatedAt, @CreatedAt
        );
        SELECT COUNT(*) FROM @Inserted;
        """;

    /// <summary>
    /// Parameterized duplicate lookup using the exact source identity, logical channel and business-event key.
    /// </summary>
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

    /// <summary>
    /// Validates configuration and captures SQL connection settings without opening a connection.
    /// </summary>
    /// <param name="options">Publisher configuration; validated at construction.</param>
    /// <param name="logger">Optional structured logger; a null logger uses NullLogger.</param>
    /// <exception cref="ArgumentNullException">Options are null.</exception>
    /// <exception cref="ArgumentException">Configuration is invalid.</exception>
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

    /// <summary>
    /// Validates, serializes and hashes a request, inserts it, or resolves an idempotency collision.
    /// </summary>
    /// <remarks>
    /// Uses exact source comparison for duplicate lookup and deterministic payload hash. Invalid domain input throws before I/O; internal timeout and write failure return OUTBOX_WRITE_FAILED. Caller cancellation propagates. Retry ambiguity using the same key.
    /// </remarks>
    /// <param name="message">Notification request containing channel, content and idempotency metadata.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the persisted request outcome.</returns>
    /// <exception cref="ArgumentException">The request contains invalid values.</exception>
    /// <exception cref="NotSupportedException">The payload is unsupported.</exception>
    /// <exception cref="OperationCanceledException">The caller cancels the operation.</exception>
    /// <example>
    /// <code>
    /// var result = await publisher.PublishAsync(message, cancellationToken);
    /// </code>
    /// </example>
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

    /// <summary>
    /// Inserts a pending outbox row with explicitly typed SQL parameters.
    /// </summary>
    /// <remarks>
    /// Uses the already opened non-enlisted connection and shared cancellation budget; unique-key violations are handled by the caller. Verifies that exactly one row was inserted even when database row-count reporting is disabled.
    /// </remarks>
    /// <param name="connection">Open non-enlisted SQL connection for the insert.</param>
    /// <param name="envelope">Validated immutable notification envelope.</param>
    /// <param name="payload">Serialized JSON notification payload.</param>
    /// <param name="payloadHash">Uppercase hexadecimal SHA-256 hash of the UTF-8 payload.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task that completes when the operation finishes.</returns>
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

        if (await command.ExecuteScalarAsync(cancellationToken) is not int count || count != 1)
        {
            // A drifted index with IGNORE_DUP_KEY can suppress insertion without an exception.
            // Never report Queued for a row that was not actually inserted.
            throw new InvalidOperationException("The Outbox insert did not affect exactly one row.");
        }
    }

    /// <summary>
    /// Looks up an existing row by exact source, channel and idempotency key.
    /// </summary>
    /// <remarks>
    /// Does not return another source's identifier even if the database unique index regards source names as equivalent.
    /// </remarks>
    /// <param name="connection">Open non-enlisted SQL connection used for duplicate lookup.</param>
    /// <param name="envelope">Validated immutable notification envelope.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the existing identifier and stored hash, or null.</returns>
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

    /// <summary>
    /// Recognizes SQL Server duplicate-key errors 2601 and 2627.
    /// </summary>
    /// <param name="exception">Exception to inspect or classify without exposing its message.</param>
    /// <returns>True if the SQL exception represents a unique-key violation.</returns>
    private static bool IsUniqueConstraintViolation(SqlException exception)
    {
        return exception.Number is 2601 or 2627;
    }

    /// <summary>
    /// Rejects envelope metadata exceeding SQL column limits before opening a connection.
    /// </summary>
    /// <param name="envelope">Validated immutable notification envelope.</param>
    /// <exception cref="ArgumentOutOfRangeException">The key, recipient or correlation identifier exceeds its limit.</exception>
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
