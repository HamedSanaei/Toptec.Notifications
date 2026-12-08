using System.Net;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Validates Telegram configuration without including secret values in exceptions.
/// </summary>
public static class TelegramOptionsValidator
{
    private static readonly TimeSpan MaximumRequestTimeout =
        TimeSpan.FromMilliseconds(int.MaxValue);

    public static void Validate(TelegramOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.BotToken)
            || !string.Equals(options.BotToken, options.BotToken.Trim(), StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "A Telegram BotToken without surrounding whitespace is required.",
                nameof(options));
        }

        try
        {
            _ = new TelegramBotClientOptions(options.BotToken);
        }
        catch (ArgumentException)
        {
            throw new ArgumentException(
                "The configured Telegram BotToken has an invalid format.",
                nameof(options));
        }

        if (options.RequestTimeout <= TimeSpan.Zero
            || options.RequestTimeout > MaximumRequestTimeout)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "Telegram RequestTimeout must be positive and within the supported HttpClient timeout range.");
        }

        if (options.DefaultChatId is not null)
        {
            if (string.IsNullOrWhiteSpace(options.DefaultChatId)
                || !string.Equals(
                    options.DefaultChatId,
                    options.DefaultChatId.Trim(),
                    StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "Telegram DefaultChatId cannot be empty or contain surrounding whitespace.",
                    nameof(options));
            }

            try
            {
                _ = new ChatId(options.DefaultChatId);
            }
            catch (Exception exception) when (
                exception is ArgumentException or FormatException or OverflowException)
            {
                throw new ArgumentException(
                    "Telegram DefaultChatId must be a numeric chat identifier or an @channel username.",
                    nameof(options));
            }
        }

        ValidateProxy(options.Proxy);
    }

    private static void ValidateProxy(TelegramProxyOptions proxy)
    {
        ArgumentNullException.ThrowIfNull(proxy);

        if (!Enum.IsDefined(typeof(ProxyType), proxy.Type))
        {
            throw new ArgumentOutOfRangeException(
                nameof(proxy),
                proxy.Type,
                "The Telegram proxy type is not supported.");
        }

        if (proxy.Type == ProxyType.None)
        {
            if (proxy.Host is not null
                || proxy.Port != 0
                || proxy.Username is not null
                || proxy.Password is not null)
            {
                throw new ArgumentException(
                    "Proxy host, port and credentials must be omitted when proxy type is None.",
                    nameof(proxy));
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(proxy.Host)
            || !string.Equals(proxy.Host, proxy.Host.Trim(), StringComparison.Ordinal)
            || Uri.CheckHostName(proxy.Host) == UriHostNameType.Unknown)
        {
            throw new ArgumentException(
                "A valid Telegram proxy host is required.",
                nameof(proxy));
        }

        if (proxy.Port is < 1 or > IPEndPoint.MaxPort)
        {
            throw new ArgumentOutOfRangeException(
                nameof(proxy),
                "Telegram proxy port must be between 1 and 65535.");
        }

        var hasUsername = proxy.Username is not null;
        var hasPassword = proxy.Password is not null;

        if (hasUsername != hasPassword
            || (hasUsername && string.IsNullOrWhiteSpace(proxy.Username))
            || (hasPassword && string.IsNullOrWhiteSpace(proxy.Password)))
        {
            throw new ArgumentException(
                "Telegram proxy username and password must either both be omitted or both be non-empty.",
                nameof(proxy));
        }

        if (proxy.Type == ProxyType.Socks5 && hasUsername)
        {
            if (Encoding.UTF8.GetByteCount(proxy.Username!) > byte.MaxValue
                || Encoding.UTF8.GetByteCount(proxy.Password!) > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(proxy),
                    "SOCKS5 proxy credentials cannot exceed 255 UTF-8 bytes.");
            }
        }
    }
}
