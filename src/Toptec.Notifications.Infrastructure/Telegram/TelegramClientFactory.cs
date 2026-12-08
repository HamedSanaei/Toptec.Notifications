using Telegram.Bot;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Creates a Telegram.Bot client with a dedicated direct, HTTP-proxy or SOCKS5 transport.
/// </summary>
public sealed class TelegramClientFactory
{
    private readonly TelegramHttpClientFactory _httpClientFactory;

    public TelegramClientFactory(TelegramHttpClientFactory? httpClientFactory = null)
    {
        _httpClientFactory = httpClientFactory ?? new TelegramHttpClientFactory();
    }

    public TelegramClientHandle Create(TelegramOptions options)
    {
        TelegramOptionsValidator.Validate(options);

        var httpClient = _httpClientFactory.CreateHttpClient(options);

        try
        {
            var clientOptions = new TelegramBotClientOptions(options.BotToken)
            {
                RetryCount = 0,
                RetryThreshold = 0
            };

            var client = new TelegramBotClient(clientOptions, httpClient);
            return new TelegramClientHandle(client, httpClient);
        }
        catch (ArgumentException)
        {
            httpClient.Dispose();
            throw new InvalidOperationException(
                "The Telegram Bot client could not be initialized from the supplied configuration.");
        }
        catch
        {
            httpClient.Dispose();
            throw;
        }
    }
}
