using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Sends one plain-text notification through Telegram and returns a provider-independent result.
/// </summary>
/// <remarks>
/// Uses explicit or default routing, propagates caller cancellation, maps provider exceptions and logs safe metadata only. External acceptance does not guarantee exactly-once delivery.
/// </remarks>
public sealed class TelegramSender : INotificationChannelSender
{
    private static readonly EventId DeliverySucceededEvent =
        new(1500, "TelegramDeliverySucceeded");

    private static readonly EventId DeliveryFailedEvent =
        new(1503, "TelegramDeliveryFailed");

    private readonly ITelegramBotClient _client;
    private readonly TelegramRecipientResolver _recipientResolver;
    private readonly INotificationErrorClassifier _errorMapper;
    private readonly ILogger<TelegramSender> _logger;

    /// <summary>
    /// Creates the sender with a bot client, destination resolver, classifier and optional logger.
    /// </summary>
    /// <remarks>
    /// The client lifetime belongs to the transport handle or caller.
    /// </remarks>
    /// <param name="client">Configured Telegram.Bot client.</param>
    /// <param name="recipientResolver">Resolver for explicit and default chat destinations.</param>
    /// <param name="errorMapper">Provider-independent exception classifier.</param>
    /// <param name="logger">Optional structured logger.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public TelegramSender(
        ITelegramBotClient client,
        TelegramRecipientResolver recipientResolver,
        INotificationErrorClassifier errorMapper,
        ILogger<TelegramSender>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(recipientResolver);
        ArgumentNullException.ThrowIfNull(errorMapper);

        _client = client;
        _recipientResolver = recipientResolver;
        _errorMapper = errorMapper;
        _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TelegramSender>.Instance;
    }

    /// <summary>
    /// Gets the single logical channel supported by this sender: Telegram.
    /// </summary>
    public NotificationChannel Channel => NotificationChannel.Telegram;

    /// <summary>
    /// Attempts one Telegram text delivery and maps the outcome to a success or classified failure.
    /// </summary>
    /// <remarks>
    /// Unsupported content and invalid destinations are permanent failures. No application-level retry occurs here. Caller cancellation is rethrown, while provider timeout and network errors are classified.
    /// </remarks>
    /// <param name="notification">Validated notification envelope to dispatch.</param>
    /// <param name="cancellationToken">Token used to cancel the asynchronous operation.</param>
    /// <returns>A task yielding the delivery result; on success the provider message ID is formatted invariantly.</returns>
    /// <exception cref="ArgumentNullException">The envelope is null.</exception>
    /// <exception cref="ArgumentException">The envelope belongs to a different channel.</exception>
    /// <exception cref="OperationCanceledException">The caller cancels the send.</exception>
    /// <example>
    /// <code>
    /// var result = await sender.SendAsync(envelope, cancellationToken);
    /// </code>
    /// </example>
    public async Task<NotificationDeliveryResult> SendAsync(
        NotificationEnvelope notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        if (notification.Channel != Channel)
        {
            throw new ArgumentException(
                "TelegramSender can only send Telegram notifications.",
                nameof(notification));
        }

        if (notification.Content is not TextContent textContent)
        {
            var unsupportedContentError = new NotificationErrorClassification(
                "TELEGRAM_CONTENT_UNSUPPORTED",
                NotificationErrorKind.Permanent);

            _logger.LogError(
                DeliveryFailedEvent,
                "Telegram notification delivery failed because the content type is unsupported. {NotificationId} {ErrorCode} {DurationMs}",
                notification.Id,
                unsupportedContentError.ErrorCode,
                0);

            return NotificationDeliveryResult.Failure(unsupportedContentError);
        }

        Stopwatch? stopwatch = null;

        try
        {
            var chatId = _recipientResolver.Resolve(notification);
            stopwatch = Stopwatch.StartNew();

            var sentMessage = await _client.SendMessage(
                chatId,
                textContent.Text,
                cancellationToken: cancellationToken);

            stopwatch.Stop();
            var providerMessageId = sentMessage.MessageId.ToString(
                System.Globalization.CultureInfo.InvariantCulture);

            _logger.LogInformation(
                DeliverySucceededEvent,
                "Telegram notification delivery succeeded. {NotificationId} {ProviderMessageId} {DurationMs}",
                notification.Id,
                providerMessageId,
                stopwatch.Elapsed.TotalMilliseconds);

            return NotificationDeliveryResult.Success(providerMessageId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            stopwatch?.Stop();
            var error = _errorMapper.Classify(exception);
            var durationMs = stopwatch?.Elapsed.TotalMilliseconds ?? 0;

            if (error.Kind == NotificationErrorKind.Transient)
            {
                _logger.LogWarning(
                    DeliveryFailedEvent,
                    "Telegram notification delivery failed with a transient error. {NotificationId} {ErrorCode} {DurationMs}",
                    notification.Id,
                    error.ErrorCode,
                    durationMs);
            }
            else
            {
                _logger.LogError(
                    DeliveryFailedEvent,
                    "Telegram notification delivery failed with a permanent error. {NotificationId} {ErrorCode} {DurationMs}",
                    notification.Id,
                    error.ErrorCode,
                    durationMs);
            }

            return NotificationDeliveryResult.Failure(error);
        }
    }
}
