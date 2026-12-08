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
    public void Error_classification_rejects_an_undefined_kind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NotificationErrorClassification(
                "UNKNOWN",
                (NotificationErrorKind)999));
    }

    [Fact]
    public void Error_classification_rejects_non_positive_retry_delays()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new NotificationErrorClassification(
                "RATE_LIMITED",
                NotificationErrorKind.Transient,
                TimeSpan.Zero));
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
