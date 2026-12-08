namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Holds Telegram provider settings configured by the host.
/// </summary>
/// <remarks>
/// Do not mutate after registration. Supply bot token and proxy credentials through secure configuration. Validate before constructing clients.
/// </remarks>
/// <example>
/// <code>
/// var options = new TelegramOptions { BotToken = botToken, DefaultChatId = "-1001234567890" };
/// </code>
/// </example>
public sealed class TelegramOptions
{
    /// <summary>
    /// Gets or sets the required bot token with no surrounding whitespace.
    /// </summary>
    /// <remarks>
    /// Never log, commit or hard-code a production token.
    /// </remarks>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional default numeric chat identifier or channel username.
    /// </summary>
    /// <remarks>
    /// An explicit recipient takes precedence. Configure a default for messages without a recipient.
    /// </remarks>
    public string? DefaultChatId { get; set; }

    /// <summary>
    /// Gets or sets the HTTP request and connection timeout; defaults to 30 seconds.
    /// </summary>
    /// <remarks>
    /// Must be positive, fit Int32 milliseconds and be shorter than the worker lease minus one second.
    /// </remarks>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the dedicated Telegram proxy configuration; defaults to direct connection.
    /// </summary>
    public TelegramProxyOptions Proxy { get; set; } = new();
}

/// <summary>
/// Holds the proxy endpoint and optional credentials used only for Telegram.
/// </summary>
/// <remarks>
/// Proxy authentication is not a substitute for a trusted network; the Telegram HTTPS request still uses normal TLS validation.
/// </remarks>
/// <example>
/// <code>
/// var proxy = new TelegramProxyOptions { Type = ProxyType.Socks5, Host = "proxy.example", Port = 1080 };
/// </code>
/// </example>
public sealed class TelegramProxyOptions
{
    /// <summary>
    /// Gets or sets the proxy protocol; None disables proxy use.
    /// </summary>
    public ProxyType Type { get; set; }

    /// <summary>
    /// Gets or sets the proxy hostname or IP address; required for HTTP or SOCKS5.
    /// </summary>
    public string? Host { get; set; }

    /// <summary>
    /// Gets or sets the proxy port, 1 through 65535 when enabled and zero for None.
    /// </summary>
    public int Port { get; set; }

    /// <summary>
    /// Gets or sets the optional proxy username; supply it together with Password.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>
    /// Gets or sets the optional proxy password.
    /// </summary>
    /// <remarks>
    /// Treat it as a secret. SOCKS5 credentials are limited to 255 UTF-8 bytes each.
    /// </remarks>
    public string? Password { get; set; }
}

/// <summary>
/// Identifies the supported dedicated Telegram transport modes.
/// </summary>
public enum ProxyType
{
    /// <summary>
    /// Connect directly without inheriting host proxy settings.
    /// </summary>
    None = 0,
    /// <summary>
    /// Use an HTTP proxy with optional credentials.
    /// </summary>
    Http = 1,
    /// <summary>
    /// Use a SOCKS5 proxy with optional username/password authentication and remote DNS.
    /// </summary>
    Socks5 = 2
}
