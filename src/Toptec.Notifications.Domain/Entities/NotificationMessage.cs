using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Describes a consumer request before it receives a persisted identity, source and payload version.
/// </summary>
/// <remarks>
/// Reuse the same idempotency key and content for a retry of the same business event. Use a new key for a distinct event. Do not include secrets in correlation identifiers.
/// </remarks>
/// <example>
/// <code>
/// var message = new NotificationMessage { Channel = NotificationChannel.Telegram, Content = new TextContent("Payment received."), IdempotencyKey = "payment:123" };
/// </code>
/// </example>
public sealed record NotificationMessage
{
    /// <summary>
    /// Gets or initializes the logical destination channel; it must be a defined NotificationChannel value.
    /// </summary>
    public NotificationChannel Channel { get; init; }

    /// <summary>
    /// Gets or initializes required non-null content; version 1 supports TextContent.
    /// </summary>
    public required NotificationContent Content { get; init; }

    /// <summary>
    /// Gets or initializes the stable business-event key, scoped to source and channel.
    /// </summary>
    /// <remarks>
    /// The publisher trims surrounding whitespace and accepts at most 256 characters. Keys are case-sensitive.
    /// </remarks>
    public required string IdempotencyKey { get; init; }

    /// <summary>
    /// Gets or initializes the optional channel-specific destination.
    /// </summary>
    /// <remarks>
    /// When null, the provider may use its configured default. A supplied value cannot be blank and must fit 512 characters.
    /// </remarks>
    public string? Recipient { get; init; }

    /// <summary>
    /// Gets or initializes an optional trace identifier shared with the originating operation.
    /// </summary>
    /// <remarks>
    /// Use a nonsecret identifier of at most 128 characters. It is included in the serialized idempotency payload.
    /// </remarks>
    public string? CorrelationId { get; init; }
}
