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
        ErrorCode = NormalizeErrorCode(errorCode);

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

        Kind = kind;
        RetryAfter = retryAfter;
    }

    private static string NormalizeErrorCode(string errorCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);

        var normalized = errorCode.Trim();

        if (!char.IsAsciiLetterOrDigit(normalized[0])
            || normalized.Any(character =>
                !char.IsAsciiLetterOrDigit(character)
                && character is not ('.' or '-' or '_')))
        {
            throw new ArgumentException(
                "Error code must contain only ASCII letters, digits, dots, hyphens or underscores.",
                nameof(errorCode));
        }

        return normalized;
    }
}
