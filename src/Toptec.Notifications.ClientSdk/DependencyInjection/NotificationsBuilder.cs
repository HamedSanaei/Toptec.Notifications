using Microsoft.Extensions.DependencyInjection;

namespace Toptec.Notifications.ClientSdk.DependencyInjection;

/// <summary>
/// Fluent registration boundary shared with the Hosting package.
/// </summary>
public sealed class NotificationsBuilder
{
    public IServiceCollection Services { get; }

    internal NotificationsBuilder(IServiceCollection services)
    {
        Services = services;
    }
}
