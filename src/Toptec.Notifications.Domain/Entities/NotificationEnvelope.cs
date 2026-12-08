using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.ValueObjects;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Carries validated, immutable notification identity, routing, content and creation metadata.
/// </summary>
/// <remarks>
/// Create assigns the current payload version; Restore preserves the persisted version. Timestamp values are normalized to UTC.
/// </remarks>
public sealed record NotificationEnvelope
{
    /// <summary>
    /// Initializes an envelope with already validated components.
    /// </summary>
    /// <remarks>
    /// Use Create or Restore rather than bypassing CreateCore.
    /// </remarks>
    /// <param name="id">Nonempty notification identifier; when optional, null requests generation.</param>
    /// <param name="sourceSystem">Configured consumer identity; must be stable across replicas.</param>
    /// <param name="channel">Logical destination channel.</param>
    /// <param name="content">Non-null versioned content to deliver.</param>
    /// <param name="recipient">Optional explicit recipient; null permits provider default routing.</param>
    /// <param name="payloadVersion">Persisted payload schema version.</param>
    /// <param name="idempotencyKey">Stable business-event key within the source and channel.</param>
    /// <param name="correlationId">Optional nonsecret operation correlation identifier.</param>
    /// <param name="createdAt">Creation timestamp to normalize to UTC; must not be default.</param>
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

    /// <summary>
    /// Gets the nonempty identifier assigned to the persisted request.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the normalized consumer identity used for ownership and idempotency.
    /// </summary>
    public SourceSystem SourceSystem { get; }

    /// <summary>
    /// Gets the validated logical destination channel.
    /// </summary>
    public NotificationChannel Channel { get; }

    /// <summary>
    /// Gets the immutable payload to be serialized or dispatched.
    /// </summary>
    public NotificationContent Content { get; }

    /// <summary>
    /// Gets the explicit destination, or null when the sender should resolve a default.
    /// </summary>
    public Recipient? Recipient { get; }

    /// <summary>
    /// Gets the payload schema version used to interpret Content.
    /// </summary>
    public PayloadVersion PayloadVersion { get; }

    /// <summary>
    /// Gets the normalized key identifying the business event within its source and channel.
    /// </summary>
    public IdempotencyKey IdempotencyKey { get; }

    /// <summary>
    /// Gets the optional operation correlation identifier.
    /// </summary>
    public CorrelationId? CorrelationId { get; }

    /// <summary>
    /// Gets the creation timestamp normalized to UTC.
    /// </summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>
    /// Creates a validated envelope for a new notification request.
    /// </summary>
    /// <remarks>
    /// A missing identifier is generated; the current payload version is used. Persistence-specific size limits are checked separately by the publisher.
    /// </remarks>
    /// <param name="message">Consumer request containing channel, content and key.</param>
    /// <param name="sourceSystem">Configured consumer identity.</param>
    /// <param name="createdAt">Nondefault creation timestamp.</param>
    /// <param name="id">Optional nonempty identifier; null generates a new GUID.</param>
    /// <returns>The immutable envelope ready for serialization and persistence.</returns>
    /// <exception cref="ArgumentNullException">A required argument or content is null.</exception>
    /// <exception cref="ArgumentException">The identifier is empty or a required or supplied value is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The channel is undefined or the timestamp is default.</exception>
    /// <example>
    /// <code>
    /// var envelope = NotificationEnvelope.Create(message, new SourceSystem("InsuranceAI"), DateTimeOffset.UtcNow);
    /// </code>
    /// </example>
    public static NotificationEnvelope Create(
        NotificationMessage message,
        SourceSystem sourceSystem,
        DateTimeOffset createdAt,
        Guid? id = null)
    {
        return CreateCore(
            message,
            sourceSystem,
            PayloadVersion.Current,
            createdAt,
            id);
    }

    /// <summary>
    /// Rehydrates an envelope using its original persisted identity and payload version.
    /// </summary>
    /// <remarks>
    /// Intended for trusted persistence adapters after hash and payload validation. Does not silently upgrade an older payload.
    /// </remarks>
    /// <param name="message">Notification request containing channel, content and idempotency metadata.</param>
    /// <param name="sourceSystem">Configured consumer identity; must be stable across replicas.</param>
    /// <param name="payloadVersion">Persisted payload schema version.</param>
    /// <param name="createdAt">Creation timestamp to normalize to UTC; must not be default.</param>
    /// <param name="id">Required nonempty persisted identifier.</param>
    /// <returns>The validated envelope with the supplied version and identity.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The identifier or a string value is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The channel or timestamp is invalid.</exception>
    /// <example>
    /// <code>
    /// var envelope = NotificationEnvelope.Restore(message, sourceSystem, new PayloadVersion(1), persistedCreatedAt, persistedId);
    /// </code>
    /// </example>
    public static NotificationEnvelope Restore(
        NotificationMessage message,
        SourceSystem sourceSystem,
        PayloadVersion payloadVersion,
        DateTimeOffset createdAt,
        Guid id)
    {
        ArgumentNullException.ThrowIfNull(payloadVersion);

        return CreateCore(
            message,
            sourceSystem,
            payloadVersion,
            createdAt,
            id);
    }

    /// <summary>
    /// Validates common invariants and normalizes optional routing and correlation metadata.
    /// </summary>
    /// <remarks>
    /// Both new and restored envelopes pass through this boundary.
    /// </remarks>
    /// <param name="message">Notification request containing channel, content and idempotency metadata.</param>
    /// <param name="sourceSystem">Configured consumer identity; must be stable across replicas.</param>
    /// <param name="payloadVersion">Persisted payload schema version.</param>
    /// <param name="createdAt">Creation timestamp to normalize to UTC; must not be default.</param>
    /// <param name="id">Existing nonempty identifier, or null to generate one.</param>
    /// <returns>A new immutable envelope.</returns>
    private static NotificationEnvelope CreateCore(
        NotificationMessage message,
        SourceSystem sourceSystem,
        PayloadVersion payloadVersion,
        DateTimeOffset createdAt,
        Guid? id)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(sourceSystem);
        ArgumentNullException.ThrowIfNull(payloadVersion);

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
            payloadVersion,
            idempotencyKey,
            correlationId,
            createdAt.ToUniversalTime());
    }
}
