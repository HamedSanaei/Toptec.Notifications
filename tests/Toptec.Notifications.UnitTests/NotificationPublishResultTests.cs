using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Xunit;

namespace Toptec.Notifications.UnitTests;

/// <summary>
/// Verifies enqueue outcome factories and safe machine-readable error-code rules.
/// </summary>
public sealed class NotificationPublishResultTests
{
    /// <summary>
    /// Verifies that queued contains the new notification identifier.
    /// </summary>
    [Fact]
    public void Queued_contains_the_new_notification_identifier()
    {
        var id = Guid.NewGuid();

        var result = NotificationPublishResult.Queued(id);

        Assert.Equal(NotificationPublishStatus.Queued, result.Status);
        Assert.Equal(id, result.NotificationId);
        Assert.Null(result.ErrorCode);
    }

    /// <summary>
    /// Verifies that already exists may include the existing notification identifier.
    /// </summary>
    [Fact]
    public void Already_exists_may_include_the_existing_notification_identifier()
    {
        var id = Guid.NewGuid();

        var result = NotificationPublishResult.AlreadyExists(id);

        Assert.Equal(NotificationPublishStatus.AlreadyExists, result.Status);
        Assert.Equal(id, result.NotificationId);
    }

    /// <summary>
    /// Verifies that failed exposes only an optional machine readable error code.
    /// </summary>
    [Fact]
    public void Failed_exposes_only_an_optional_machine_readable_error_code()
    {
        var result = NotificationPublishResult.Failed(" OUTBOX_UNAVAILABLE ");

        Assert.Equal(NotificationPublishStatus.Failed, result.Status);
        Assert.Equal("OUTBOX_UNAVAILABLE", result.ErrorCode);
        Assert.Null(result.NotificationId);
    }

    /// <summary>
    /// Verifies that failed allows an unspecified error code.
    /// </summary>
    [Fact]
    public void Failed_allows_an_unspecified_error_code()
    {
        var result = NotificationPublishResult.Failed();

        Assert.Equal(NotificationPublishStatus.Failed, result.Status);
        Assert.Null(result.ErrorCode);
    }

    /// <summary>
    /// Verifies that idempotency conflict may include the existing notification identifier.
    /// </summary>
    [Fact]
    public void Idempotency_conflict_may_include_the_existing_notification_identifier()
    {
        var id = Guid.NewGuid();

        var result = NotificationPublishResult.IdempotencyConflict(id);

        Assert.Equal(NotificationPublishStatus.IdempotencyConflict, result.Status);
        Assert.Equal(id, result.NotificationId);
    }

    /// <summary>
    /// Verifies that queued rejects an empty identifier.
    /// </summary>
    [Fact]
    public void Queued_rejects_an_empty_identifier()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationPublishResult.Queued(Guid.Empty));
    }

    /// <summary>
    /// Verifies that already exists rejects an empty identifier.
    /// </summary>
    [Fact]
    public void Already_exists_rejects_an_empty_identifier()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationPublishResult.AlreadyExists(Guid.Empty));
    }

    /// <summary>
    /// Verifies that idempotency conflict rejects an empty identifier.
    /// </summary>
    [Fact]
    public void Idempotency_conflict_rejects_an_empty_identifier()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationPublishResult.IdempotencyConflict(Guid.Empty));
    }

    /// <summary>
    /// Verifies that failed rejects a blank error code when supplied.
    /// </summary>
    [Fact]
    public void Failed_rejects_a_blank_error_code_when_supplied()
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationPublishResult.Failed("  "));
    }

    /// <summary>
    /// Verifies that failed rejects free form error messages.
    /// </summary>
    /// <param name="errorCode">Invalid free-form error string used by this theory case.</param>
    [Theory]
    [InlineData("Database write failed: password=secret")]
    [InlineData("System.TimeoutException: request failed")]
    [InlineData("OUTBOX_UNAVAILABLE\nConnection string: secret")]
    public void Failed_rejects_free_form_error_messages(string errorCode)
    {
        Assert.Throws<ArgumentException>(() =>
            NotificationPublishResult.Failed(errorCode));
    }
}
