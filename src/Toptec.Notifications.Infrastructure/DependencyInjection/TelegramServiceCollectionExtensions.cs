using Microsoft.Extensions.DependencyInjection;
using Toptec.Notifications.Application.Abstractions;
using Toptec.Notifications.Infrastructure.Telegram;

namespace Toptec.Notifications.Infrastructure.DependencyInjection;

public static class TelegramServiceCollectionExtensions
{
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
