using Microsoft.Extensions.DependencyInjection;

namespace Toptec.Notifications.ClientSdk.DependencyInjection;

/// <summary>
/// Holds the service collection for fluent notification registration.
/// </summary>
/// <remarks>
/// This is a registration-time object, not a runtime service or service provider.
/// </remarks>
public sealed class NotificationsBuilder
{
    /// <summary>
    /// Gets the underlying service collection used by subsequent fluent extensions.
    /// </summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// Wraps the service collection without building a provider.
    /// </summary>
    /// <param name="services">Service collection to configure during host registration.</param>
    internal NotificationsBuilder(IServiceCollection services)
    {
        Services = services;
    }
}
