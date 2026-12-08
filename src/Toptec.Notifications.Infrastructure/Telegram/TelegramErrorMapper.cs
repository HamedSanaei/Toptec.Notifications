using System.Net.Sockets;
using Telegram.Bot.Exceptions;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Infrastructure.Telegram;

/// <summary>
/// Maps Telegram and transport failures to safe, provider-independent error metadata.
/// </summary>
public sealed class TelegramErrorMapper : INotificationErrorClassifier
{
    public NotificationErrorClassification Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        if (exception is AggregateException aggregateException)
        {
            var innerExceptions = aggregateException.Flatten().InnerExceptions;

            foreach (var innerException in innerExceptions)
            {
                var classification = Classify(innerException);

                if (classification.ErrorCode != "TELEGRAM_UNEXPECTED_ERROR")
                {
                    return classification;
                }
            }
        }

        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is TelegramRecipientException recipientException)
            {
                return new NotificationErrorClassification(
                    recipientException.ErrorCode,
                    NotificationErrorKind.Permanent);
            }

            if (current is ApiRequestException apiException)
            {
                return ClassifyApiError(apiException);
            }

            if (current is TimeoutException or OperationCanceledException)
            {
                return new NotificationErrorClassification(
                    "TELEGRAM_TIMEOUT",
                    NotificationErrorKind.Transient);
            }

            if (current is HttpRequestException or IOException or SocketException)
            {
                return new NotificationErrorClassification(
                    "TELEGRAM_NETWORK_ERROR",
                    NotificationErrorKind.Transient);
            }
        }

        return new NotificationErrorClassification(
            "TELEGRAM_UNEXPECTED_ERROR",
            NotificationErrorKind.Transient);
    }

    private static NotificationErrorClassification ClassifyApiError(
        ApiRequestException exception)
    {
        if (exception.ErrorCode == 429)
        {
            var retryAfterSeconds = exception.Parameters?.RetryAfter;
            TimeSpan? retryAfter = retryAfterSeconds is > 0
                ? TimeSpan.FromSeconds(retryAfterSeconds.Value)
                : null;

            return new NotificationErrorClassification(
                "TELEGRAM_RATE_LIMITED",
                NotificationErrorKind.Transient,
                retryAfter);
        }

        if (exception.ErrorCode == 408
            || exception.ErrorCode is >= 500 and <= 599)
        {
            return new NotificationErrorClassification(
                "TELEGRAM_SERVER_ERROR",
                NotificationErrorKind.Transient);
        }

        if (exception.ErrorCode is >= 400 and <= 499)
        {
            var errorCode = exception.ErrorCode switch
            {
                400 => "TELEGRAM_BAD_REQUEST",
                401 => "TELEGRAM_UNAUTHORIZED",
                403 => "TELEGRAM_FORBIDDEN",
                404 => "TELEGRAM_NOT_FOUND",
                _ => "TELEGRAM_API_REJECTED"
            };

            return new NotificationErrorClassification(
                errorCode,
                NotificationErrorKind.Permanent);
        }

        return new NotificationErrorClassification(
            "TELEGRAM_API_ERROR",
            NotificationErrorKind.Transient);
    }
}
