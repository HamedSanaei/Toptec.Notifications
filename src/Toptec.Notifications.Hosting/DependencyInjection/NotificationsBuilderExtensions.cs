using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Application.Processing;
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.Hosting.BackgroundProcessing;
using Toptec.Notifications.Hosting.Options;
using Toptec.Notifications.Infrastructure.DependencyInjection;
using Toptec.Notifications.Infrastructure.Telegram;

namespace Toptec.Notifications.Hosting.DependencyInjection;

public static class NotificationsBuilderExtensions
{
    public static NotificationsBuilder AddBackgroundProcessing(this NotificationsBuilder builder, Action<BackgroundProcessingOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        var services = builder.Services;
        if (services.Any(x => x.ServiceType == typeof(BackgroundProcessingOptions)))
        {
            return builder;
        }

        var options = new BackgroundProcessingOptions();
        configure(options);
        var sdk = (NotificationsOptions)services.Single(x => x.ServiceType == typeof(NotificationsOptions)).ImplementationInstance!;
        services.AddSingleton(options);
        services.AddNotificationsPersistence(sdk.ConnectionString, sdk.SourceSystem);
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        services.AddSingleton<IHostedService, NotificationWorker>();
        return builder;
    }

    public static NotificationsBuilder AddTelegram(this NotificationsBuilder builder, Action<TelegramOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        if (builder.Services.Any(x => x.ServiceType == typeof(TelegramOptions)))
        {
            return builder;
        }

        var options = new TelegramOptions();
        configure(options);
        builder.Services.RegisterTelegram(options);
        return builder;
    }
}
