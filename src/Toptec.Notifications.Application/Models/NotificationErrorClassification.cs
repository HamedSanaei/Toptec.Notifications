using Toptec.Notifications.Application.Enums;

namespace Toptec.Notifications.Application.Models;

/// <summary>
/// Carries a stable safe error code, retry classification and optional provider delay.
/// </summary>
/// <remarks>
/// Codes use ASCII letters, digits, dots, hyphens or underscores and start with a letter or digit. The store limits codes to 128 characters; never include secrets.
/// </remarks>
public sealed record NotificationErrorClassification
{
    /// <summary>
    /// Gets the normalized machine-readable code.
    /// </summary>
    public string ErrorCode { get; }

    /// <summary>
    /// Gets whether the failure is transient or permanent.
    /// </summary>
    public NotificationErrorKind Kind { get; }

    /// <summary>
    /// Gets the optional positive provider-requested delay before the next attempt.
    /// </summary>
    public TimeSpan? RetryAfter { get; }

    /// <summary>
    /// Creates validated provider-independent failure metadata.
    /// </summary>
    /// <param name="errorCode">Nonblank machine-readable code.</param>
    /// <param name="kind">Defined transient or permanent error kind.</param>
    /// <param name="retryAfter">Optional positive provider delay.</param>
    /// <exception cref="ArgumentException">The code is blank or contains invalid characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is undefined or the supplied delay is not positive.</exception>
    /// <example>
    /// <code>
    /// new NotificationErrorClassification("RATE_LIMIT", NotificationErrorKind.Transient, TimeSpan.FromSeconds(60))
    /// </code>
    /// </example>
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

    /// <summary>
    /// Trims a code and validates its ASCII alphabet without exposing it in exception messages.
    /// </summary>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    /// <returns>The validated code.</returns>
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
