using Telegram.Bot;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Constructs a Telegram.Bot client with its own configured HTTP transport.
/// </summary>
/// <remarks>
/// Disables library-level retry so the application owns retry policy. Dispose the returned handle when no longer needed.
/// </remarks>
public sealed class TelegramClientFactory
{
    private readonly TelegramHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Creates a client factory using the supplied transport factory or a default instance.
    /// </summary>
    /// <param name="httpClientFactory">Optional transport factory; null selects the default implementation.</param>
    public TelegramClientFactory(TelegramHttpClientFactory? httpClientFactory = null)
    {
        _httpClientFactory = httpClientFactory ?? new TelegramHttpClientFactory();
    }

    /// <summary>
    /// Validates options and constructs the bot client and owned HTTP transport without sending a request.
    /// </summary>
    /// <remarks>
    /// The caller or dependency injection container must dispose the returned handle. The HTTP client is disposed if bot construction fails.
    /// </remarks>
    /// <param name="options">Configuration options for this component.</param>
    /// <returns>An owned Telegram client handle.</returns>
    /// <exception cref="ArgumentException">Options are invalid.</exception>
    /// <exception cref="InvalidOperationException">The bot client cannot be initialized.</exception>
    /// <example>
    /// <code>
    /// using var handle = new TelegramClientFactory().Create(options);
    /// </code>
    /// </example>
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
