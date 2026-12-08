using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.Serialization;
using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class NotificationPayloadSerializerTests
{
    [Fact]
    public void Serialize_is_deterministic_and_deserializes_the_complete_payload()
    {
        var envelope = NotificationEnvelope.Create(
            new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent("Sale created."),
                IdempotencyKey = "sale-123-created",
                Recipient = "-1001234567890",
                CorrelationId = "correlation-123"
            },
            new SourceSystem("InsuranceAI"),
            new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

        var firstPayload = NotificationPayloadSerializer.Serialize(envelope);
        var secondPayload = NotificationPayloadSerializer.Serialize(envelope);
        var content = NotificationPayloadSerializer.DeserializeContent(
            firstPayload,
            envelope.PayloadVersion.Value,
            envelope.Recipient?.Value,
            envelope.CorrelationId?.Value);

        Assert.Equal(firstPayload, secondPayload);
        Assert.Equal("Sale created.", Assert.IsType<TextContent>(content).Text);
    }

    [Fact]
    public void Deserialize_rejects_a_payload_version_mismatch()
    {
        var envelope = CreateEnvelope();
        var payload = NotificationPayloadSerializer.Serialize(envelope);

        Assert.Throws<InvalidDataException>(() =>
            NotificationPayloadSerializer.DeserializeContent(
                payload,
                expectedVersion: 2,
                expectedRecipient: null,
                expectedCorrelationId: null));
    }

    [Fact]
    public void Deserialize_rejects_metadata_that_differs_from_indexed_columns()
    {
        var envelope = CreateEnvelope();
        var payload = NotificationPayloadSerializer.Serialize(envelope);

        Assert.Throws<InvalidDataException>(() =>
            NotificationPayloadSerializer.DeserializeContent(
                payload,
                expectedVersion: 1,
                expectedRecipient: "different-recipient",
                expectedCorrelationId: null));
    }

    [Fact]
    public void Deserialize_rejects_malformed_json()
    {
        Assert.Throws<InvalidDataException>(() =>
            NotificationPayloadSerializer.DeserializeContent(
                "{invalid",
                expectedVersion: 1,
                expectedRecipient: null,
                expectedCorrelationId: null));
    }

    private static NotificationEnvelope CreateEnvelope()
    {
        return NotificationEnvelope.Create(
            new NotificationMessage
            {
                Channel = NotificationChannel.Telegram,
                Content = new TextContent("Test payload."),
                IdempotencyKey = "test-payload"
            },
            new SourceSystem("UnitTests"),
            DateTimeOffset.UtcNow);
    }
}
