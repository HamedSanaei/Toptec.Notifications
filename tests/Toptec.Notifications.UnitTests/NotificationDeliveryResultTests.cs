using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Xunit;

namespace Toptec.Notifications.UnitTests;

/// <summary>
/// Verifies success and failure result invariants and safe error classification rules.
/// </summary>
public sealed class NotificationDeliveryResultTests
{
    /// <summary>
    /// Verifies that success may include a provider message identifier.
    /// </summary>
    [Fact]
    public void Success_may_include_a_provider_message_identifier()
    {
        var result = NotificationDeliveryResult.Success(" provider-123 ");

        Assert.True(result.Succeeded);
        Assert.Equal("provider-123", result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    /// <summary>
    /// Verifies that success allows a missing provider message identifier.
    /// </summary>
    [Fact]
    public void Success_allows_a_missing_provider_message_identifier()
    {
        var result = NotificationDeliveryResult.Success();

        Assert.True(result.Succeeded);
        Assert.Null(result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    /// <summary>
    /// Verifies that success rejects a blank provider message identifier when supplied.
    /// </summary>
    [Fact]
    public void Success_rejects_a_blank_provider_message_identifier_when_supplied()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationDeliveryResult.Success(" "));
    }

    /// <summary>
    /// Verifies that failure contains provider independent error metadata.
    /// </summary>
    [Fact]
    public void Failure_contains_provider_independent_error_metadata()
    {
        var error = new NotificationErrorClassification(
            "RATE_LIMITED",
            NotificationErrorKind.Transient,
            TimeSpan.FromSeconds(30));

        var result = NotificationDeliveryResult.Failure(error);

        Assert.False(result.Succeeded);
        Assert.Null(result.ProviderMessageId);
        Assert.Same(error, result.Error);
    }

    /// <summary>
    /// Verifies that failure rejects a null error classification.
    /// </summary>
    [Fact]
    public void Failure_rejects_a_null_error_classification()
    {
        Assert.Throws<ArgumentNullException>(() =>
            NotificationDeliveryResult.Failure(null!));
    }

    /// <summary>
    /// Verifies that error classification normalizes a machine readable error code.
    /// </summary>
    [Fact]
    public void Error_classification_normalizes_a_machine_readable_error_code()
    {
        var error = new NotificationErrorClassification(
            " RATE_LIMITED ",
            NotificationErrorKind.Transient);

        Assert.Equal("RATE_LIMITED", error.ErrorCode);
    }

    /// <summary>
    /// Verifies that error classification rejects free form error messages.
    /// </summary>
    /// <param name="errorCode">Invalid free-form error string used by this theory case.</param>
    [Theory]
    [InlineData("Telegram request failed: token=secret")]
    [InlineData("System.TimeoutException: request failed")]
    [InlineData("RATE_LIMITED\nsecret")]
    public void Error_classification_rejects_free_form_error_messages(string errorCode)
    {
        Assert.Throws<ArgumentException>(() =>
            new NotificationErrorClassification(
                errorCode,
                NotificationErrorKind.Transient));
    }

    /// <summary>
    /// Verifies that error classification rejects an undefined kind.
    /// </summary>
    [Fact]
    public void Error_classification_rejects_an_undefined_kind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NotificationErrorClassification(
                "UNKNOWN",
                (NotificationErrorKind)999));
    }

    /// <summary>
    /// Verifies that error classification rejects non positive retry delays.
    /// </summary>
    /// <param name="seconds">Zero or negative retry delay used by the invalid-input test.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Error_classification_rejects_non_positive_retry_delays(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NotificationErrorClassification(
                "RATE_LIMITED",
                NotificationErrorKind.Transient,
                TimeSpan.FromSeconds(seconds)));
    }

    /// <summary>
    /// Verifies that error classification rejects a blank error code.
    /// </summary>
    [Fact]
    public void Error_classification_rejects_a_blank_error_code()
    {
        Assert.Throws<ArgumentException>(() =>
            new NotificationErrorClassification(
                " ",
                NotificationErrorKind.Permanent));
    }
}
