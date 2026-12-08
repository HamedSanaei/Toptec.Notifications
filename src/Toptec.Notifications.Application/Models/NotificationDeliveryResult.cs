namespace Toptec.Notifications.Application.Models;

/// <summary>
/// Represents a provider-independent outcome of an attempted delivery.
/// </summary>
/// <remarks>
/// Success has no error; failure has no provider message identifier. This is separate from the persistence outcome.
/// </remarks>
public sealed record NotificationDeliveryResult
{
    /// <summary>
    /// Initializes the result state after factory validation.
    /// </summary>
    /// <param name="succeeded">Whether the delivery was acknowledged.</param>
    /// <param name="providerMessageId">Optional nonblank provider-assigned message identifier.</param>
    /// <param name="error">Provider-independent failure classification.</param>
    private NotificationDeliveryResult(
        bool succeeded,
        string? providerMessageId,
        NotificationErrorClassification? error)
    {
        Succeeded = succeeded;
        ProviderMessageId = providerMessageId;
        Error = error;
    }

    /// <summary>
    /// Gets whether the provider acknowledged delivery.
    /// </summary>
    public bool Succeeded { get; }

    /// <summary>
    /// Gets the optional provider-assigned identifier of a successful delivery.
    /// </summary>
    public string? ProviderMessageId { get; }

    /// <summary>
    /// Gets the error classification for failure, or null for success.
    /// </summary>
    public NotificationErrorClassification? Error { get; }

    /// <summary>
    /// Creates a successful delivery result.
    /// </summary>
    /// <remarks>
    /// A provider identifier is optional; the worker drops identifiers exceeding the storage limit without resending the successful notification.
    /// </remarks>
    /// <param name="providerMessageId">Optional nonblank provider-assigned message identifier.</param>
    /// <returns>A successful result.</returns>
    /// <exception cref="ArgumentException">The supplied identifier is blank.</exception>
    /// <example>
    /// <code>
    /// NotificationDeliveryResult.Success("42")
    /// </code>
    /// </example>
    public static NotificationDeliveryResult Success(string? providerMessageId = null)
    {
        return new NotificationDeliveryResult(
            succeeded: true,
            NormalizeOptional(providerMessageId, nameof(providerMessageId)),
            error: null);
    }

    /// <summary>
    /// Creates a failed delivery result containing safe retry metadata.
    /// </summary>
    /// <param name="error">Provider-independent failure classification.</param>
    /// <returns>A failed result without a provider message identifier.</returns>
    /// <exception cref="ArgumentNullException">The error is null.</exception>
    /// <example>
    /// <code>
    /// var result = NotificationDeliveryResult.Failure(new NotificationErrorClassification("NETWORK_ERROR", NotificationErrorKind.Transient));
    /// </code>
    /// </example>
    public static NotificationDeliveryResult Failure(
        NotificationErrorClassification error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new NotificationDeliveryResult(
            succeeded: false,
            providerMessageId: null,
            error);
    }

    /// <summary>
    /// Trims an optional nonblank identifier.
    /// </summary>
    /// <param name="value">Value to validate, normalize or write.</param>
    /// <param name="parameterName">Name of the originating argument for validation exceptions.</param>
    /// <returns>The trimmed identifier or null.</returns>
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
