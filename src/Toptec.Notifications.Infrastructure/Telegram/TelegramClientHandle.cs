using Telegram.Bot;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Owns the Telegram client transport lifetime.
/// </summary>
public sealed class TelegramClientHandle : IDisposable
{
    private readonly HttpClient _httpClient;

    internal TelegramClientHandle(ITelegramBotClient client, HttpClient httpClient)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(httpClient);

        Client = client;
        _httpClient = httpClient;
    }

    public ITelegramBotClient Client { get; }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}
