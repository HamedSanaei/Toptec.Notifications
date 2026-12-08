using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Xunit;

namespace Toptec.Notifications.UnitTests;

public sealed class NotificationDeliveryResultTests
{
    [Fact]
    public void Success_may_include_a_provider_message_identifier()
    {
        var result = NotificationDeliveryResult.Success(" provider-123 ");

        Assert.True(result.Succeeded);
        Assert.Equal("provider-123", result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Success_allows_a_missing_provider_message_identifier()
    {
        var result = NotificationDeliveryResult.Success();

        Assert.True(result.Succeeded);
        Assert.Null(result.ProviderMessageId);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Success_rejects_a_blank_provider_message_identifier_when_supplied()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationDeliveryResult.Success(" "));
    }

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

    [Fact]
    public void Failure_rejects_a_null_error_classification()
    {
        Assert.Throws<ArgumentNullException>(() =>
            NotificationDeliveryResult.Failure(null!));
    }

    [Fact]
    public void Error_classification_normalizes_a_machine_readable_error_code()
    {
        var error = new NotificationErrorClassification(
            " RATE_LIMITED ",
            NotificationErrorKind.Transient);

        Assert.Equal("RATE_LIMITED", error.ErrorCode);
    }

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

    [Fact]
    public void Error_classification_rejects_an_undefined_kind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NotificationErrorClassification(
                "UNKNOWN",
                (NotificationErrorKind)999));
    }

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

    [Fact]
    public void Error_classification_rejects_a_blank_error_code()
    {
        Assert.Throws<ArgumentException>(() =>
            new NotificationErrorClassification(
                " ",
                NotificationErrorKind.Permanent));
    }
}
