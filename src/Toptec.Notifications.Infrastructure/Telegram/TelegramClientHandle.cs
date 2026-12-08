using Telegram.Bot;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Owns the lifetime of the Telegram client transport.
/// </summary>
/// <remarks>
/// Reuse through the registered singleton; dispose when the service provider shuts down. Do not dispose while requests are in flight.
/// </remarks>
public sealed class TelegramClientHandle : IDisposable
{
    private readonly HttpClient _httpClient;

    /// <summary>
    /// Associates the configured bot client with the HTTP client it owns.
    /// </summary>
    /// <param name="client">Configured bot client used for delivery.</param>
    /// <param name="httpClient">HTTP transport associated with the client.</param>
    internal TelegramClientHandle(ITelegramBotClient client, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(httpClient);

        Client = client;
        _httpClient = httpClient;
    }

    /// <summary>
    /// Gets the Telegram.Bot client backed by the owned transport.
    /// </summary>
    public ITelegramBotClient Client { get; }

    /// <summary>
    /// Disposes the HTTP transport and its underlying handler.
    /// </summary>
    /// <remarks>
    /// After disposal, the associated bot client must not be used.
    /// </remarks>
    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
