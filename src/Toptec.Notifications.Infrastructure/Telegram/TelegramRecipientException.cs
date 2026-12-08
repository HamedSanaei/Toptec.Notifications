namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Represents a safe, provider-specific recipient resolution failure.
/// </summary>
public sealed class TelegramRecipientException : Exception
{
    public string ErrorCode { get; }

    public TelegramRecipientException(string errorCode)
        : base("The Telegram recipient could not be resolved.")
    {
        ErrorCode = errorCode;
    }
}
