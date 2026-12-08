using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

/// <summary>
/// Verifies case-sensitive key comparison and safe handling of source names that collide under SQL collation.
/// </summary>
public sealed class IdempotencyCollationIntegrationTests
{
    /// <summary>
    /// Verifies that idempotency key comparison preserves case.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Idempotency_key_comparison_preserves_case()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        var publisher = new SqlNotificationPublisher(
            new NotificationsOptions
            {
                SourceSystem = "CaseSensitiveTests",
                ConnectionString = database.ConnectionString
            },
            NullLogger<SqlNotificationPublisher>.Instance);

        var upperCase = await publisher.PublishAsync(CreateMessage("Sale-Created"));
        var lowerCase = await publisher.PublishAsync(CreateMessage("sale-created"));

        Assert.Equal(NotificationPublishStatus.Queued, upperCase.Status);
        Assert.Equal(NotificationPublishStatus.Queued, lowerCase.Status);
        Assert.NotEqual(upperCase.NotificationId, lowerCase.NotificationId);

        await using var context = database.CreateDbContext();
        Assert.Equal(2, await context.OutboxMessages.CountAsync());
    }

    /// <summary>
    /// Verifies that case variant source never returns another sources notification id.
    /// </summary>
    /// <returns>A task that completes when the operation finishes.</returns>
    [SqlServerFact]
    public async Task Case_variant_source_never_returns_another_sources_notification_id()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();
        var upper = new SqlNotificationPublisher(new NotificationsOptions
        {
            SourceSystem = "SourceA",
            ConnectionString = database.ConnectionString
        });
        var lower = new SqlNotificationPublisher(new NotificationsOptions
        {
            SourceSystem = "sourcea",
            ConnectionString = database.ConnectionString
        });
        var first = await upper.PublishAsync(CreateMessage("same"));
        var second = await lower.PublishAsync(CreateMessage("same"));
        Assert.Equal(NotificationPublishStatus.Queued, first.Status);
        // The existing unique index follows the database's source collation.
        // On a case-insensitive database this fails; on a case-sensitive one it queues.
        Assert.Contains(second.Status, new[] { NotificationPublishStatus.Queued, NotificationPublishStatus.Failed });
        Assert.NotEqual(first.NotificationId, second.NotificationId);
    }

    /// <summary>
    /// Builds a deterministic Telegram test request using the supplied key.
    /// </summary>
    /// <param name="idempotencyKey">Stable business-event key within the source and channel.</param>
    /// <returns>A notification message with fixed text.</returns>
    private static NotificationMessage CreateMessage(string idempotencyKey)
    {
        return new NotificationMessage
        {
            Channel = NotificationChannel.Telegram,
            Content = new TextContent("Same payload."),
            IdempotencyKey = idempotencyKey
        };
    }
}
