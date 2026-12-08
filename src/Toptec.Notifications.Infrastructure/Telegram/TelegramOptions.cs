namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Provider-specific Telegram settings. Secrets are supplied by the consuming host.
/// </summary>
public sealed class TelegramOptions
{
    public string BotToken { get; set; } = string.Empty;

    public string? DefaultChatId { get; set; }

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public TelegramProxyOptions Proxy { get; set; } = new();
}

/// <summary>
/// Proxy settings isolated to the Telegram HTTP transport.
/// </summary>
public sealed class TelegramProxyOptions
{
    public ProxyType Type { get; set; }

    public string? Host { get; set; }

    public int Port { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }
}

public enum ProxyType
{
    None = 0,
    Http = 1,
    Socks5 = 2
}
