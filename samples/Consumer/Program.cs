using Toptec.Notifications.ClientSdk.Abstractions;
using Toptec.Notifications.ClientSdk.DependencyInjection;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Toptec.Notifications.Hosting.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
var notifications = builder.Services.AddToptecNotifications(o =>
{
    o.SourceSystem = "ConsumerSample";
    o.ConnectionString = builder.Configuration.GetConnectionString("Notifications")
        ?? "Server=localhost;Database=Notifications;Integrated Security=true";
});
notifications.AddBackgroundProcessing(o =>
{
    o.Enabled = builder.Configuration.GetValue<bool>("Notifications:Enabled");
});
if (builder.Configuration["Notifications:Telegram:BotToken"] is { } token)
{
    notifications.AddTelegram(o =>
    {
        o.BotToken = token;
        o.DefaultChatId = builder.Configuration["Notifications:Telegram:DefaultChatId"];
    });
}
var app = builder.Build();
app.MapGet("/", () => "Consumer sample");
app.MapPost("/demo", async (INotificationPublisher publisher, CancellationToken ct) =>
    await publisher.PublishAsync(new NotificationMessage
    {
        Channel = NotificationChannel.Telegram,
        Content = new TextContent("Demo notification"),
        IdempotencyKey = Guid.NewGuid().ToString()
    }, ct));
app.Run();
