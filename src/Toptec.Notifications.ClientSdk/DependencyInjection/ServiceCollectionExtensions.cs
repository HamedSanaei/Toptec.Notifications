using Microsoft.Extensions.DependencyInjection;
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;

namespace Toptec.Notifications.ClientSdk.DependencyInjection;

/// <summary>
/// Provides the ClientSdk registration entry point for host applications.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the options and singleton SQL publisher and returns the fluent registration boundary.
    /// </summary>
    /// <remarks>
    /// Registration validates local configuration without opening a connection. Invoke once per service collection; migrations are managed separately.
    /// </remarks>
    /// <param name="services">Service collection to configure during host registration.</param>
    /// <param name="configure">Callback that sets options before the services are registered.</param>
    /// <returns>The builder wrapping the same service collection.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">The supplied settings are invalid.</exception>
    /// <exception cref="InvalidOperationException">Notifications have already been registered.</exception>
    /// <example>
    /// <code>
    /// services.AddToptecNotifications(o =&gt; { o.SourceSystem = "InsuranceAI"; o.ConnectionString = connectionString; });
    /// </code>
    /// </example>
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
