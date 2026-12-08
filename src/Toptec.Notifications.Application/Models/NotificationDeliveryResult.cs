namespace Toptec.Notifications.Application.Models;

/// <summary>
/// Represents a channel-independent delivery result returned by a sender.
/// </summary>
public sealed record NotificationDeliveryResult
{
    private NotificationDeliveryResult(
        bool succeeded,
        string? providerMessageId,
        NotificationErrorClassification? error)
    {
        Succeeded = succeeded;
        ProviderMessageId = providerMessageId;
        Error = error;
    }

    public bool Succeeded { get; }

    public string? ProviderMessageId { get; }

    public NotificationErrorClassification? Error { get; }

    public static NotificationDeliveryResult Success(string? providerMessageId = null)
    {
        return new NotificationDeliveryResult(
            succeeded: true,
            NormalizeOptional(providerMessageId, nameof(providerMessageId)),
            error: null);
    }

    public static NotificationDeliveryResult Failure(
        NotificationErrorClassification error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new NotificationDeliveryResult(
            succeeded: false,
            providerMessageId: null,
            error);
    }

    private static string? NormalizeOptional(string? value, string parameterName)
    {
        if (value is null)
        {
            return null;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return value.Trim();
    }
}
