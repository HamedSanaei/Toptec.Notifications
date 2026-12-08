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

/// <summary>
/// Adds the optional hosted worker and Telegram provider to the ClientSdk fluent registration boundary.
/// </summary>
/// <remarks>
/// Register the ClientSdk first. Runtime configuration is validated before processing begins; registration does not migrate or connect to the database.
/// </remarks>
public static class NotificationsBuilderExtensions
{
    /// <summary>
    /// Registers the source-scoped SQL store, dispatcher and background worker.
    /// </summary>
    /// <remarks>
    /// Repeated calls keep the first registration. The worker does not change host-wide BackgroundService failure policy or apply migrations.
    /// </remarks>
    /// <param name="builder">Fluent NotificationsBuilder returned by AddToptecNotifications.</param>
    /// <param name="configure">Callback that sets options before the services are registered.</param>
    /// <returns>The same fluent builder.</returns>
    /// <exception cref="ArgumentNullException">The builder or configuration callback is null.</exception>
    /// <example>
    /// <code>
    /// builder.AddBackgroundProcessing(o =&gt; { o.MaxConcurrency = 2; o.LeaseDuration = TimeSpan.FromMinutes(2); });
    /// </code>
    /// </example>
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

    /// <summary>
    /// Registers the Telegram settings and lazily created sender and HTTP transport.
    /// </summary>
    /// <remarks>
    /// Repeated calls keep the first registration. Supply secrets from secure host configuration, not literals in source control.
    /// </remarks>
    /// <param name="builder">Fluent NotificationsBuilder returned by AddToptecNotifications.</param>
    /// <param name="configure">Callback that sets options before the services are registered.</param>
    /// <returns>The same fluent builder.</returns>
    /// <exception cref="ArgumentNullException">The builder or configuration callback is null.</exception>
    /// <example>
    /// <code>
    /// builder.AddTelegram(o =&gt; { o.BotToken = botToken; o.DefaultChatId = chatId; });
    /// </code>
    /// </example>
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
