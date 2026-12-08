using Toptec.Notifications.Application.Enums;

namespace Toptec.Notifications.Application.Models;

/// <summary>
/// Provider-independent classification of a delivery error.
/// Only a stable error code and retry metadata cross the Application boundary.
/// </summary>
public sealed record NotificationErrorClassification
{
    public string ErrorCode { get; }

    public NotificationErrorKind Kind { get; }

    public TimeSpan? RetryAfter { get; }

    public NotificationErrorClassification(
        string errorCode,
        NotificationErrorKind kind,
        TimeSpan? retryAfter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);

        if (!Enum.IsDefined(typeof(NotificationErrorKind), kind))
        {
            throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "The notification error kind is not supported.");
        }

        if (retryAfter is { } delay && delay <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(retryAfter),
                delay,
                "Retry delay must be greater than zero.");
        }

        ErrorCode = errorCode.Trim();
        Kind = kind;
        RetryAfter = retryAfter;
    }
}
