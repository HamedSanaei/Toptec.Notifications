using System.Text.Json;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Domain.Serialization;

/// <summary>
/// Serializes and restores the versioned payload without depending on provider-specific types.
/// </summary>
/// <remarks>
/// Version 1 uses deterministic camel-case JSON. Recipient and correlation metadata participate in the hash; the hash detects corruption, not malicious tampering.
/// </remarks>
public static class NotificationPayloadSerializer
{
    /// <summary>
    /// Identifies the JSON format supported by the current serializer.
    /// </summary>
    private const int TextPayloadVersion = 1;

    /// <summary>
    /// Shared immutable-in-use camel-case JSON settings used for deterministic payload serialization.
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Serializes the supported envelope content and optional metadata deterministically.
    /// </summary>
    /// <remarks>
    /// Only TextContent with payload version 1 is supported. Preserve serialization compatibility while existing outbox rows remain.
    /// </remarks>
    /// <param name="envelope">Validated immutable notification envelope.</param>
    /// <returns>A JSON string suitable for storage and SHA-256 hashing.</returns>
    /// <exception cref="ArgumentNullException">The envelope is null.</exception>
    /// <exception cref="NotSupportedException">The payload version or content type is unsupported.</exception>
    /// <example>
    /// <code>
    /// string json = NotificationPayloadSerializer.Serialize(envelope);
    /// </code>
    /// </example>
    public static string Serialize(NotificationEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (envelope.PayloadVersion.Value != TextPayloadVersion)
        {
            throw new NotSupportedException(
                $"Payload version {envelope.PayloadVersion.Value} is not supported for serialization.");
        }

        var (contentType, text) = envelope.Content switch
        {
            TextContent content => ("text", content.Text),
            _ => throw new NotSupportedException(
                $"Notification content type '{envelope.Content.GetType().Name}' is not supported by payload version {envelope.PayloadVersion.Value}.")
        };

        var document = new PayloadDocument(
            envelope.PayloadVersion.Value,
            contentType,
            text,
            envelope.Recipient?.Value,
            envelope.CorrelationId?.Value);

        return JsonSerializer.Serialize(document, JsonOptions);
    }

    /// <summary>
    /// Validates persisted version and routing metadata before reconstructing content.
    /// </summary>
    /// <remarks>
    /// The caller must validate the stored hash independently. Invalid JSON, unsupported versions and mismatched metadata must not be sent.
    /// </remarks>
    /// <param name="payload">Persisted JSON payload whose hash has already been checked by the caller.</param>
    /// <param name="expectedVersion">Positive version read from the persisted payload-version column.</param>
    /// <param name="expectedRecipient">Recipient read from the indexed column; may be null.</param>
    /// <param name="expectedCorrelationId">Correlation identifier read from the indexed column; may be null.</param>
    /// <returns>The restored channel-independent content.</returns>
    /// <exception cref="ArgumentException">The payload is null, empty or whitespace.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The expected version is not positive.</exception>
    /// <exception cref="InvalidDataException">The JSON, metadata, version or content is invalid.</exception>
    /// <example>
    /// <code>
    /// var content = NotificationPayloadSerializer.DeserializeContent(json, 1, recipient, correlationId);
    /// </code>
    /// </example>
    public static NotificationContent DeserializeContent(
        string payload,
        int expectedVersion,
        string? expectedRecipient,
        string? expectedCorrelationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        if (expectedVersion <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedVersion));
        }

        PayloadDocument document;

        try
        {
            document = JsonSerializer.Deserialize<PayloadDocument>(payload, JsonOptions)
                ?? throw new InvalidDataException("Notification payload is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Notification payload is not valid JSON.", exception);
        }

        if (document.Version != expectedVersion)
        {
            throw new InvalidDataException(
                "Notification payload version does not match the Outbox column.");
        }

        if (!string.Equals(document.Recipient, expectedRecipient, StringComparison.Ordinal)
            || !string.Equals(document.CorrelationId, expectedCorrelationId, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Notification payload metadata does not match the Outbox columns.");
        }

        return expectedVersion switch
        {
            TextPayloadVersion => DeserializeVersion1(document),
            _ => throw new InvalidDataException(
                $"Notification payload version '{expectedVersion}' is not supported.")
        };
    }

    /// <summary>
    /// Restores nonblank text from the version-one JSON document.
    /// </summary>
    /// <param name="document">Deserialized version-one payload document.</param>
    /// <returns>The reconstructed TextContent.</returns>
    /// <exception cref="InvalidDataException">The content type or text is invalid.</exception>
    private static NotificationContent DeserializeVersion1(PayloadDocument document)
    {
        return document.ContentType switch
        {
            "text" when !string.IsNullOrWhiteSpace(document.Text) =>
                new TextContent(document.Text),
            "text" => throw new InvalidDataException("Text notification payload is empty."),
            _ => throw new InvalidDataException(
                $"Notification content type '{document.ContentType}' is not supported.")
        };
    }

    /// <summary>
    /// Represents the exact JSON contract for version-one serialization.
    /// </summary>
    /// <remarks>
    /// Changing property names, ordering or values may break persisted hashes and idempotency.
    /// </remarks>
    /// <param name="Version">Version number serialized in the payload document.</param>
    /// <param name="ContentType">Discriminator identifying the serialized content type.</param>
    /// <param name="Text">Plain-text content of the notification.</param>
    /// <param name="Recipient">Optional explicit recipient; null permits provider default routing.</param>
    /// <param name="CorrelationId">Optional nonsecret operation correlation identifier.</param>
    private sealed record PayloadDocument(
        int Version,
        string ContentType,
        string Text,
        string? Recipient,
        string? CorrelationId);
}
