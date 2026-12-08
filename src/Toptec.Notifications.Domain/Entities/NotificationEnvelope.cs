using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.ValueObjects;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Immutable, self-contained notification contract shared by publishing and dispatch.
/// </summary>
public sealed record NotificationEnvelope
{
    private NotificationEnvelope(
        Guid id,
        SourceSystem sourceSystem,
        NotificationChannel channel,
        NotificationContent content,
        Recipient? recipient,
        PayloadVersion payloadVersion,
        IdempotencyKey idempotencyKey,
        CorrelationId? correlationId,
        DateTimeOffset createdAt)
    {
        Id = id;
        SourceSystem = sourceSystem;
        Channel = channel;
        Content = content;
        Recipient = recipient;
        PayloadVersion = payloadVersion;
        IdempotencyKey = idempotencyKey;
        CorrelationId = correlationId;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public SourceSystem SourceSystem { get; }

    public NotificationChannel Channel { get; }

    public NotificationContent Content { get; }

    public Recipient? Recipient { get; }

    public PayloadVersion PayloadVersion { get; }

    public IdempotencyKey IdempotencyKey { get; }

    public CorrelationId? CorrelationId { get; }

    public DateTimeOffset CreatedAt { get; }

    public static NotificationEnvelope Create(
        NotificationMessage message,
        SourceSystem sourceSystem,
        DateTimeOffset createdAt,
        Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sourceSystem);

        if (!Enum.IsDefined(typeof(NotificationChannel), message.Channel))
        {
            throw new ArgumentOutOfRangeException(
                nameof(message),
                message.Channel,
                "The notification channel is not supported.");
        }

        ArgumentNullException.ThrowIfNull(message.Content);

        if (createdAt == default)
        {
            throw new ArgumentOutOfRangeException(
                nameof(createdAt),
                "A notification creation timestamp is required.");
        }

        var notificationId = id ?? Guid.NewGuid();

        if (notificationId == Guid.Empty)
        {
            throw new ArgumentException(
                "Notification identifier cannot be empty.",
                nameof(id));
        }

        var idempotencyKey = new IdempotencyKey(message.IdempotencyKey);
        var recipient = message.Recipient is null
            ? null
            : new Recipient(message.Recipient);
        var correlationId = message.CorrelationId is null
            ? null
            : new CorrelationId(message.CorrelationId);

        return new NotificationEnvelope(
            notificationId,
            sourceSystem,
            message.Channel,
            message.Content,
            recipient,
            PayloadVersion.Current,
            idempotencyKey,
            correlationId,
            createdAt.ToUniversalTime());
    }
}
