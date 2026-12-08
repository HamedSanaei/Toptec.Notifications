namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Represents a recipient-resolution failure with a stable machine-readable code and generic message.
/// </summary>
public sealed class TelegramRecipientException : Exception
{
    /// <summary>
    /// Gets the safe recipient-resolution error code for classification.
    /// </summary>
    public string ErrorCode { get; }

    /// <summary>
    /// Creates an exception with a generic message and the supplied stable code.
    /// </summary>
    /// <remarks>
    /// The caller must supply a safe code, not recipient details or exception text.
    /// </remarks>
    /// <param name="errorCode">Stable machine-readable error code; do not include sensitive data.</param>
    public TelegramRecipientException(string errorCode)
        : base("The Telegram recipient could not be resolved.")
    {
        ErrorCode = errorCode;
    }
}
