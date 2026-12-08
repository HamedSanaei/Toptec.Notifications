using System.Text.Json;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Domain.Serialization;

/// <summary>
/// Serializes the versioned, provider-independent payload stored in the Outbox.
/// </summary>
public static class NotificationPayloadSerializer
{
    private const int TextPayloadVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    /// <summary>
    /// Produces a deterministic JSON representation of the notification payload.
    /// Recipient and correlation metadata are included so idempotency compares the
    /// complete request rather than text alone.
    /// </summary>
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
    /// Restores content and verifies the payload metadata against its indexed columns.
    /// </summary>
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

    private sealed record PayloadDocument(
        int Version,
        string ContentType,
        string Text,
        string? Recipient,
        string? CorrelationId);
}
