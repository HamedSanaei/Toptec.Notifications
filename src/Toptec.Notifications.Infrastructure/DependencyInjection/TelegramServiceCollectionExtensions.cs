using Microsoft.Extensions.DependencyInjection;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Infrastructure.Telegram;

namespace Toptec.Notifications.Infrastructure.DependencyInjection;

/// <summary>
/// Registers the infrastructure-level Telegram provider and its owned transport.
/// </summary>
public static class TelegramServiceCollectionExtensions
{
    /// <summary>
    /// Registers Telegram options, a lazily constructed singleton client handle and a singleton sender.
    /// </summary>
    /// <remarks>
    /// Use the fluent Hosting entry point for duplicate-registration protection. The service provider owns and disposes the transport; no bot request is made at registration.
    /// </remarks>
    /// <param name="services">Service collection to configure during host registration.</param>
    /// <param name="options">Configuration options for this component.</param>
    public static void RegisterTelegram(this IServiceCollection services, TelegramOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<TelegramClientHandle>(_ => new TelegramClientFactory().Create(options));
        services.AddSingleton<INotificationChannelSender>(provider => new TelegramSender(
            provider.GetRequiredService<TelegramClientHandle>().Client,
            new TelegramRecipientResolver(options),
            new TelegramErrorMapper(),
            provider.GetService<Microsoft.Extensions.Logging.ILogger<TelegramSender>>()));
    }
}
