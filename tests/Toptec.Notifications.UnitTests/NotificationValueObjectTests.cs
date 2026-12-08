using Toptec.Notifications.Domain.ValueObjects;
using Xunit;

namespace Toptec.Notifications.UnitTests;

/// <summary>
/// Verifies normalized value objects, case preservation and validation of version and identifier inputs.
/// </summary>
public sealed class NotificationValueObjectTests
{
    /// <summary>
    /// Verifies that source system trims surrounding whitespace.
    /// </summary>
    /// <param name="input">Source name with surrounding whitespace to normalize.</param>
    /// <param name="expected">Expected source value after trimming.</param>
    [Theory]
    [InlineData("  InsuranceAI  ", "InsuranceAI")]
    [InlineData("  Billing  ", "Billing")]
    public void Source_system_trims_surrounding_whitespace(string input, string expected)
    {
        Assert.Equal(expected, new SourceSystem(input).Value);
    }

    /// <summary>
    /// Verifies that source system rejects blank values.
    /// </summary>
    /// <param name="input">Invalid blank source name used by this theory case.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Source_system_rejects_blank_values(string input)
    {
        Assert.Throws<ArgumentException>(() => new SourceSystem(input));
    }

    /// <summary>
    /// Verifies that idempotency key preserves case and trims whitespace.
    /// </summary>
    [Fact]
    public void Idempotency_key_preserves_case_and_trims_whitespace()
    {
        var key = new IdempotencyKey("  Sale-Created-123  ");

        Assert.Equal("Sale-Created-123", key.Value);
    }

    /// <summary>
    /// Verifies that recipient is channel agnostic and trims whitespace.
    /// </summary>
    [Fact]
    public void Recipient_is_channel_agnostic_and_trims_whitespace()
    {
        var recipient = new Recipient("  @private_channel  ");

        Assert.Equal("@private_channel", recipient.Value);
    }

    /// <summary>
    /// Verifies that correlation id rejects blank values.
    /// </summary>
    [Fact]
    public void Correlation_id_rejects_blank_values()
    {
        Assert.Throws<ArgumentException>(() => new CorrelationId(" "));
    }

    /// <summary>
    /// Verifies that payload version must be positive.
    /// </summary>
    /// <param name="value">Nonpositive schema version used by this theory case.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Payload_version_must_be_positive(int value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PayloadVersion(value));
    }

    /// <summary>
    /// Verifies that current payload version is one.
    /// </summary>
    [Fact]
    public void Current_payload_version_is_one()
    {
        Assert.Equal(1, PayloadVersion.Current.Value);
    }
}
