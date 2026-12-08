using Telegram.Bot.Types;
using Toptec.Notifications.Domain.Entities;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Resolves the Telegram destination by preferring an explicit recipient over the configured default.
/// </summary>
public sealed class TelegramRecipientResolver
{
    private readonly string? _defaultChatId;

    /// <summary>
    /// Captures the configured default destination for subsequent resolution.
    /// </summary>
    /// <param name="options">Configuration options for this component.</param>
    /// <exception cref="ArgumentNullException">Options are null.</exception>
    public TelegramRecipientResolver(TelegramOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _defaultChatId = options.DefaultChatId;
    }

    /// <summary>
    /// Converts the explicit or default destination into a Telegram chat identifier.
    /// </summary>
    /// <remarks>
    /// Does not contact Telegram or verify membership or permissions.
    /// </remarks>
    /// <param name="notification">Validated notification envelope to dispatch.</param>
    /// <returns>The Telegram ChatId to use for delivery.</returns>
    /// <exception cref="ArgumentNullException">The envelope is null.</exception>
    /// <exception cref="TelegramRecipientException">The destination is missing or cannot be parsed.</exception>
    /// <example>
    /// <code>
    /// var chatId = resolver.Resolve(envelope);
    /// </code>
    /// </example>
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
