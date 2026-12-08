using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Converts provider exceptions into safe, provider-independent retry metadata.
/// </summary>
public interface INotificationErrorClassifier
{
    /// <summary>
    /// Maps a provider or transport exception to a stable code and retry kind.
    /// </summary>
    /// <remarks>
    /// Do not copy raw exception messages or credentials into the result.
    /// </remarks>
    /// <param name="exception">Exception to inspect or classify without exposing its message.</param>
    /// <returns>The classified failure.</returns>
    NotificationErrorClassification Classify(Exception exception);
}
