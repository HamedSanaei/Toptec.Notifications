using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class NotificationValueObjectTests
{
    [Theory]
    [InlineData("  InsuranceAI  ", "InsuranceAI")]
    [InlineData("  Billing  ", "Billing")]
    public void Source_system_trims_surrounding_whitespace(string input, string expected)
    {
        Assert.Equal(expected, new SourceSystem(input).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Source_system_rejects_blank_values(string input)
    {
        Assert.Throws<ArgumentException>(() => new SourceSystem(input));
    }

    [Fact]
    public void Idempotency_key_preserves_case_and_trims_whitespace()
    {
        var key = new IdempotencyKey("  Sale-Created-123  ");

        Assert.Equal("Sale-Created-123", key.Value);
    }

    [Fact]
    public void Recipient_is_channel_agnostic_and_trims_whitespace()
    {
        var recipient = new Recipient("  @private_channel  ");

        Assert.Equal("@private_channel", recipient.Value);
    }

    [Fact]
    public void Correlation_id_rejects_blank_values()
    {
        Assert.Throws<ArgumentException>(() => new CorrelationId(" "));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Payload_version_must_be_positive(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PayloadVersion(value));
    }

    [Fact]
    public void Current_payload_version_is_one()
    {
        Assert.Equal(1, PayloadVersion.Current.Value);
    }
}
