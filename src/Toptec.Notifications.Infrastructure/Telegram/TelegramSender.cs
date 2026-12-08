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
/// Sends text notifications through Telegram and returns channel-independent results.
/// </summary>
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

    public NotificationChannel Channel => NotificationChannel.Telegram;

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
