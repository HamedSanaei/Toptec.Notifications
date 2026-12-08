using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

/// <summary>
/// Verifies domain envelope creation, validation and normalization.
/// </summary>
public sealed class NotificationEnvelopeTests
{
    /// <summary>
    /// Verifies that create builds an immutable envelope from a message.
    /// </summary>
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

    /// <summary>
    /// Verifies that create generates an identifier when one is not supplied.
    /// </summary>
    [Fact]
    public void Create_generates_an_identifier_when_one_is_not_supplied()
    {
        var envelope = NotificationEnvelope.Create(
            CreateMessage(),
            new SourceSystem("InsuranceAI"),
            DateTimeOffset.UtcNow);

        Assert.NotEqual(Guid.Empty, envelope.Id);
    }

    /// <summary>
    /// Verifies that create uses payload contract version one.
    /// </summary>
    [Fact]
    public void Create_uses_payload_contract_version_one()
    {
        var envelope = NotificationEnvelope.Create(
            CreateMessage(),
            new SourceSystem("InsuranceAI"),
            DateTimeOffset.UtcNow);

        Assert.Equal(1, envelope.PayloadVersion.Value);
    }

    /// <summary>
    /// Verifies that create allows recipient and correlation id to be omitted.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects an undefined channel.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects a missing channel.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects missing content.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects an empty idempotency key.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects an empty notification identifier.
    /// </summary>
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

    /// <summary>
    /// Verifies that create rejects a default creation timestamp.
    /// </summary>
    [Fact]
    public void Create_rejects_a_default_creation_timestamp()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            NotificationEnvelope.Create(
                CreateMessage(),
                new SourceSystem("InsuranceAI"),
                default));
    }

    /// <summary>
    /// Verifies that create rejects a blank source system.
    /// </summary>
    [Fact]
    public void Create_rejects_a_blank_source_system()
    {
        Assert.Throws<ArgumentException>(() =>
            new SourceSystem("  "));
    }

    /// <summary>
    /// Verifies that text content rejects empty text.
    /// </summary>
    [Fact]
    public void Text_content_rejects_empty_text()
    {
        Assert.Throws<ArgumentException>(() => new TextContent("  "));
    }

    /// <summary>
    /// Builds a valid baseline message for envelope validation tests.
    /// </summary>
    /// <returns>The baseline notification request.</returns>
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
