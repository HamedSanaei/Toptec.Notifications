# Toptec.Notifications

[![CI](https://github.com/HamedSanaei/Toptec.Notifications/actions/workflows/ci.yml/badge.svg)](https://github.com/HamedSanaei/Toptec.Notifications/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/Toptec.Notifications.Hosting)](https://www.nuget.org/packages/Toptec.Notifications.Hosting)

Reliable background notifications for .NET 8 and .NET 10. Queue messages in SQL Server and deliver them through Telegram without blocking on the external provider.

- SQL Server Outbox using ADO.NET (no EF Core).
- In-process background worker, retries and dead-letter handling.
- Stable idempotency keys and source-scoped processing.
- Telegram text messages, with optional HTTP or SOCKS5 proxy.

## Quick start

### 1. Install

~~~bash
dotnet add package Toptec.Notifications.ClientSdk
dotnet add package Toptec.Notifications.Hosting
~~~

Install only ClientSdk if your application just queues notifications. Hosting adds the background worker and Telegram provider.

### 2. Prepare SQL Server

Apply [V001__InitialOutbox.sql](https://github.com/HamedSanaei/Toptec.Notifications/blob/main/database/migrations/V001__InitialOutbox.sql) once to your target database using your normal deployment process. The script is idempotent. The library never creates or migrates the database at runtime.

### 3. Configure your host

In Program.cs:

~~~csharp
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.Hosting.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddToptecNotifications(o =>
    {
        o.SourceSystem = "MyApp";
        o.ConnectionString = builder.Configuration
            .GetConnectionString("Notifications")!;
    })
    .AddBackgroundProcessing(o => o.Enabled = true)
    .AddTelegram(o =>
    {
        o.BotToken = builder.Configuration["Telegram:BotToken"]!;
        o.DefaultChatId = builder.Configuration["Telegram:ChatId"];
    });

var app = builder.Build();
app.Run();
~~~

Set ConnectionStrings__Notifications, Telegram__BotToken and Telegram__ChatId through your environment or secret store. The bot must have permission to send messages to the target chat. Never commit credentials.

### 4. Queue a message

Inject INotificationPublisher into your service and publish after the business transaction commits:

~~~csharp
using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;

public class PaymentNotifications(INotificationPublisher publisher)
{
    public Task<NotificationPublishResult> SendAsync(
        string paymentId, CancellationToken ct = default)
    {
        return publisher.PublishAsync(new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("Payment received!"),
            IdempotencyKey = $"payment:{paymentId}:received"
        }, ct);
    }
}
~~~

Register PaymentNotifications with your DI container if you want to inject it elsewhere. Set Recipient on the message to override the default chat.

## How it works

The publisher writes to SQL Server; the worker claims queued messages and sends them in the background. Queued and AlreadyExists mean the request is stored, not that Telegram has delivered it. Reuse the same key and payload when retrying an ambiguous failure. IdempotencyConflict means the key was reused with different content.

Delivery is at least once, not exactly once. The outbox uses its own database connection and transaction, independent of the business transaction. Keep a consistent SourceSystem and provider configuration across replicas. Telegram text is the built-in provider; SMS, email and push require custom senders.

## Packages

| Package | Purpose |
| --- | --- |
| [ClientSdk](https://www.nuget.org/packages/Toptec.Notifications.ClientSdk) | Publish notifications |
| [Hosting](https://www.nuget.org/packages/Toptec.Notifications.Hosting) | Background processing and provider setup |
| [Domain](https://www.nuget.org/packages/Toptec.Notifications.Domain) | Message contracts |
| [Application](https://www.nuget.org/packages/Toptec.Notifications.Application) | Dispatch and retry contracts |
| [Infrastructure](https://www.nuget.org/packages/Toptec.Notifications.Infrastructure) | SQL Server and Telegram |

## Learn more

- [GitHub repository](https://github.com/HamedSanaei/Toptec.Notifications)
- [Runnable consumer sample](https://github.com/HamedSanaei/Toptec.Notifications/tree/main/samples/Consumer)
- [SQL deployment guide](https://github.com/HamedSanaei/Toptec.Notifications/tree/main/database)
- [Detailed technical documentation (Persian)](https://github.com/HamedSanaei/Toptec.Notifications/tree/main/docs)
