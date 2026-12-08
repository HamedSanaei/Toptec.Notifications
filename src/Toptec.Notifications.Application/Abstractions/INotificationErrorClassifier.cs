using Toptec.Notifications.Application.Models;

namespace Toptec.Notifications.Application.Abstractions;

/// <summary>
/// Converts provider exceptions into safe, provider-independent retry metadata.
/// </summary>
public interface INotificationErrorClassifier
{
    NotificationErrorClassification Classify(Exception exception);
}
