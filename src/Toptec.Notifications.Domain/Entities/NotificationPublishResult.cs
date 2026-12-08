using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Represents the outcome of writing a notification request to the Outbox.
/// </summary>
public sealed record NotificationPublishResult
{
    private NotificationPublishResult(
        NotificationPublishStatus status,
        Guid? notificationId,
        string? errorCode)
    {
        Status = status;
        NotificationId = notificationId;
        ErrorCode = errorCode;
    }

    public NotificationPublishStatus Status { get; }

    public Guid? NotificationId { get; }

    /// <summary>
    /// A safe, machine-readable code; exception messages and secrets are not included.
    /// </summary>
    public string? ErrorCode { get; }

    public static NotificationPublishResult Queued(Guid notificationId)
    {
        ValidateOptionalId(notificationId, nameof(notificationId), allowNull: false);
        return new NotificationPublishResult(
            NotificationPublishStatus.Queued,
            notificationId,
            errorCode: null);
    }

    public static NotificationPublishResult AlreadyExists(Guid? notificationId = null)
    {
        ValidateOptionalId(notificationId, nameof(notificationId), allowNull: true);
        return new NotificationPublishResult(
            NotificationPublishStatus.AlreadyExists,
            notificationId,
            errorCode: null);
    }

    public static NotificationPublishResult Failed(string? errorCode = null)
    {
        return new NotificationPublishResult(
            NotificationPublishStatus.Failed,
            notificationId: null,
            NormalizeErrorCode(errorCode, nameof(errorCode)));
    }

    public static NotificationPublishResult IdempotencyConflict(
        Guid? existingNotificationId = null)
    {
        ValidateOptionalId(
            existingNotificationId,
            nameof(existingNotificationId),
            allowNull: true);

        return new NotificationPublishResult(
            NotificationPublishStatus.IdempotencyConflict,
            existingNotificationId,
            errorCode: null);
    }

    private static void ValidateOptionalId(
        Guid? value,
        string parameterName,
        bool allowNull)
    {
        if (!allowNull && value is null)
        {
            throw new ArgumentNullException(parameterName);
        }

        if (value is Guid id && id == Guid.Empty)
        {
            throw new ArgumentException(
                "Notification identifier cannot be empty.",
                parameterName);
        }
    }

    private static string? NormalizeErrorCode(string? value, string parameterName)
    {
        if (value is null)
        {
            return null;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(value);

        var normalized = value.Trim();

        if (!IsMachineReadableErrorCode(normalized))
        {
            throw new ArgumentException(
                "Error code must contain only ASCII letters, digits, dots, hyphens or underscores.",
                parameterName);
        }

        return normalized;
    }

    private static bool IsMachineReadableErrorCode(string value)
    {
        return char.IsAsciiLetterOrDigit(value[0])
            && value.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '.' or '-' or '_');
    }
}
