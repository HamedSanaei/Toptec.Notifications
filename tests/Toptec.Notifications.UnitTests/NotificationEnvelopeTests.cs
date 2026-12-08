using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class NotificationEnvelopeTests
{
    [Fact]
    public void Create_builds_an_immutable_envelope_from_a_message()
    {
        var message = new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("Sale created."),
            IdempotencyKey = "sale-123-created",
            Recipient = "  -1001234567890 ",
            CorrelationId = "  correlation-123 "
        };
        var sourceSystem = new SourceSystem(" InsuranceAI ");
        var createdAt = new DateTimeOffset(
            2026, 12, 8, 10, 0, 0, TimeSpan.FromHours(3));
        var id = Guid.NewGuid();

        var envelope = NotificationEnvelope.Create(
            message,
            sourceSystem,
            createdAt,
            id);

        Assert.Equal(id, envelope.Id);
        Assert.Equal("InsuranceAI", envelope.SourceSystem.Value);
        Assert.Equal(NotificationChannel.Telegram, envelope.Channel);
        Assert.Equal("Sale created.", Assert.IsType<TextContent>(envelope.Content).Text);
        Assert.Equal("-1001234567890", envelope.Recipient?.Value);
        Assert.Equal("sale-123-created", envelope.IdempotencyKey.Value);
        Assert.Equal("correlation-123", envelope.CorrelationId?.Value);
        Assert.Equal(PayloadVersion.Current, envelope.PayloadVersion);
        Assert.Equal(createdAt.ToUniversalTime(), envelope.CreatedAt);
    }

    [Fact]
    public void Create_generates_an_identifier_when_one_is_not_supplied()
    {
        var envelope = NotificationEnvelope.Create(
            CreateMessage(),
            new SourceSystem("InsuranceAI"),
            DateTimeOffset.UtcNow);

        Assert.NotEqual(Guid.Empty, envelope.Id);
    }

    [Fact]
    public void Create_uses_payload_contract_version_one()
    {
        var envelope = NotificationEnvelope.Create(
            CreateMessage(),
            new SourceSystem("InsuranceAI"),
            DateTimeOffset.UtcNow);

        Assert.Equal(1, envelope.PayloadVersion.Value);
    }

    [Fact]
    public void Create_allows_recipient_and_correlation_id_to_be_omitted()
    {
        var envelope = NotificationEnvelope.Create(
            CreateMessage(),
            new SourceSystem("InsuranceAI"),
            DateTimeOffset.UtcNow);

        Assert.Null(envelope.Recipient);
        Assert.Null(envelope.CorrelationId);
    }

    [Fact]
    public void Create_rejects_an_undefined_channel()
    {
        var message = CreateMessage() with
        {
            Channel = (NotificationChannel)999
        };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NotificationEnvelope.Create(
                message,
                new SourceSystem("InsuranceAI"),
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_rejects_a_missing_channel()
    {
        var message = new NotificationMessage
        {
            Content = new TextContent("Test notification."),
            IdempotencyKey = "test-notification"
        };

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NotificationEnvelope.Create(
                message,
                new SourceSystem("InsuranceAI"),
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_rejects_missing_content()
    {
        var message = CreateMessage() with { Content = null! };

        Assert.Throws<ArgumentNullException>(() =>
            NotificationEnvelope.Create(
                message,
                new SourceSystem("InsuranceAI"),
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_rejects_an_empty_idempotency_key()
    {
        var message = CreateMessage() with { IdempotencyKey = "  " };

        Assert.Throws<ArgumentException>(() =>
            NotificationEnvelope.Create(
                message,
                new SourceSystem("InsuranceAI"),
                DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Create_rejects_an_empty_notification_identifier()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationEnvelope.Create(
                CreateMessage(),
                new SourceSystem("InsuranceAI"),
                DateTimeOffset.UtcNow,
                Guid.Empty));
    }

    [Fact]
    public void Create_rejects_a_default_creation_timestamp()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NotificationEnvelope.Create(
                CreateMessage(),
                new SourceSystem("InsuranceAI"),
                default));
    }

    [Fact]
    public void Create_rejects_a_blank_source_system()
    {
        Assert.Throws<ArgumentException>(() =>
            new SourceSystem("  "));
    }

    [Fact]
    public void Text_content_rejects_empty_text()
    {
        Assert.Throws<ArgumentException>(() => new TextContent("  "));
    }

    private static NotificationMessage CreateMessage()
    {
        return new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("Test notification."),
            IdempotencyKey = "test-notification"
        };
    }
}
