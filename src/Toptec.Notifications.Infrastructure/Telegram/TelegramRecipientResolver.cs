using Telegram.Bot.Types;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Resolves an explicit notification recipient before the configured default chat.
/// </summary>
public sealed class TelegramRecipientResolver
{
    private readonly string? _defaultChatId;

    public TelegramRecipientResolver(TelegramOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _defaultChatId = options.DefaultChatId;
    }

    public ChatId Resolve(NotificationEnvelope notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var recipient = notification.Recipient?.Value ?? _defaultChatId;

        if (string.IsNullOrWhiteSpace(recipient))
        {
            throw new TelegramRecipientException("TELEGRAM_RECIPIENT_MISSING");
        }

        try
        {
            return new ChatId(recipient);
        }
        catch (Exception exception) when (
            exception is ArgumentException or FormatException or OverflowException)
        {
            throw new TelegramRecipientException("TELEGRAM_RECIPIENT_INVALID");
        }
    }
}
