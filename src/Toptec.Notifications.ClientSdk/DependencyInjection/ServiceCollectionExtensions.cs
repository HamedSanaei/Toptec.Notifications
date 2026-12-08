using Microsoft.Extensions.DependencyInjection;
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;

namespace Toptec.Notifications.ClientSdk.DependencyInjection;

/// <summary>
/// Registers the public ADO.NET notification publisher.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static NotificationsBuilder AddToptecNotifications(
        this IServiceCollection services,
        Action<NotificationsOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if (services.Any(descriptor =>
            descriptor.ServiceType == typeof(INotificationPublisher)
            || descriptor.ServiceType == typeof(NotificationsOptions)))
        {
            throw new InvalidOperationException(
                "Toptec.Notifications has already been registered in this service collection.");
        }

        var options = new NotificationsOptions();
        configure(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<INotificationPublisher, SqlNotificationPublisher>();

        return new NotificationsBuilder(services);
    }
}
