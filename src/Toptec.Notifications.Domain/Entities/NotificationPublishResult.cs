using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Domain.Entities;

/// <summary>
/// Represents the persistence outcome, not the delivery outcome.
/// </summary>
/// <remarks>
/// Queued and AlreadyExists do not mean the external provider has delivered anything. A failed or ambiguous enqueue can be retried using the original idempotency key.
/// </remarks>
public sealed record NotificationPublishResult
{
    /// <summary>
    /// Initializes a result after the factory method has validated its state.
    /// </summary>
    /// <param name="status">Lifecycle or result status represented by the value.</param>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    private NotificationPublishResult(
        NotificationPublishStatus status,
        Guid? notificationId,
        string? errorCode)
    {
        Status = status;
        NotificationId = notificationId;
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Gets the outcome of the outbox write or duplicate lookup.
    /// </summary>
    public NotificationPublishStatus Status { get; }

    /// <summary>
    /// Gets the known new or existing identifier, or null when no identifier is available.
    /// </summary>
    public Guid? NotificationId { get; }

    /// <summary>
    /// Gets an optional stable, machine-readable failure code.
    /// </summary>
    /// <remarks>
    /// Never place exception text, recipient data, or credentials in this value.
    /// </remarks>
    public string? ErrorCode { get; }

    /// <summary>
    /// Creates a result indicating a new request was persisted.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <returns>A Queued result containing the nonempty identifier.</returns>
    /// <exception cref="ArgumentException">The identifier is empty.</exception>
    /// <example>
    /// <code>
    /// var result = NotificationPublishResult.Queued(notificationId);
    /// </code>
    /// </example>
    public static NotificationPublishResult Queued(Guid notificationId)
    {
        ValidateOptionalId(notificationId, nameof(notificationId), allowNull: false);
        return new NotificationPublishResult(
            NotificationPublishStatus.Queued,
            notificationId,
            errorCode: null);
    }

    /// <summary>
    /// Creates a result indicating the same request was previously persisted.
    /// </summary>
    /// <param name="notificationId">Nonempty identifier of the persisted notification.</param>
    /// <returns>An AlreadyExists result with the known identifier if available.</returns>
    /// <exception cref="ArgumentException">A supplied identifier is empty.</exception>
    /// <example>
    /// <code>
    /// var result = NotificationPublishResult.AlreadyExists(existingId);
    /// </code>
    /// </example>
    public static NotificationPublishResult AlreadyExists(Guid? notificationId = null)
    {
        ValidateOptionalId(notificationId, nameof(notificationId), allowNull: true);
        return new NotificationPublishResult(
            NotificationPublishStatus.AlreadyExists,
            notificationId,
            errorCode: null);
    }

    /// <summary>
    /// Creates a result indicating the request could not be confirmed as persisted.
    /// </summary>
    /// <remarks>
    /// The outcome can be ambiguous if the connection fails after the database commits. Retry with the same key.
    /// </remarks>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    /// <returns>A Failed result with an optional normalized error code.</returns>
    /// <exception cref="ArgumentException">The supplied code is blank or not machine-readable.</exception>
    /// <example>
    /// <code>
    /// var result = NotificationPublishResult.Failed("OUTBOX_WRITE_FAILED");
    /// </code>
    /// </example>
    public static NotificationPublishResult Failed(string? errorCode = null)
    {
        return new NotificationPublishResult(
            NotificationPublishStatus.Failed,
            notificationId: null,
            NormalizeErrorCode(errorCode, nameof(errorCode)));
    }

    /// <summary>
    /// Creates a result indicating the same key was reused with different serialized content.
    /// </summary>
    /// <remarks>
    /// Do not blindly retry different content under the same key.
    /// </remarks>
    /// <param name="existingNotificationId">Known existing notification identifier, or null if unavailable.</param>
    /// <returns>An IdempotencyConflict result with the existing identifier if known.</returns>
    /// <exception cref="ArgumentException">A supplied identifier is empty.</exception>
    /// <example>
    /// <code>
    /// var result = NotificationPublishResult.IdempotencyConflict(existingId);
    /// </code>
    /// </example>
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

    /// <summary>
    /// Rejects disallowed null identifiers and empty GUIDs.
    /// </summary>
    /// <param name="value">Nullable GUID to validate according to the allowNull flag.</param>
    /// <param name="parameterName">Name of the originating argument for validation exceptions.</param>
    /// <param name="allowNull">Whether null is allowed for the identifier.</param>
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

    /// <summary>
    /// Trims and validates an optional machine-readable error code.
    /// </summary>
    /// <param name="value">Optional untrusted error code to normalize and validate.</param>
    /// <param name="parameterName">Name of the originating argument for validation exceptions.</param>
    /// <returns>The normalized code or null.</returns>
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

    /// <summary>
    /// Checks the allowed ASCII error-code alphabet and leading character.
    /// </summary>
    /// <param name="value">Nonempty normalized code to check against the allowed character set.</param>
    /// <returns>True for a nonempty code with a valid first character and only letters, digits, dots, hyphens or underscores.</returns>
    private static bool IsMachineReadableErrorCode(string value)
    {
        return char.IsAsciiLetterOrDigit(value[0])
            && value.All(character =>
                char.IsAsciiLetterOrDigit(character)
                || character is '.' or '-' or '_');
    }
}
