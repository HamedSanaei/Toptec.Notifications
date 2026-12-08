using System.Transactions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Toptec.Notifications.ClientSdk.Models;
using Toptec.Notifications.ClientSdk.Publishing;
using Toptec.Notifications.Domain.Abstractions;
using Toptec.Notifications.Domain.Entities;
using Toptec.Notifications.Domain.Enums;
using Xunit;

namespace Toptec.Notifications.IntegrationTests;

public sealed class OutboxFailureIsolationIntegrationTests
{
    [SqlServerFact]
    public async Task Failed_outbox_write_does_not_rollback_the_consumer_transaction()
    {
        await using var database = await SqlServerDatabase.CreateAsync();
        await database.MigrateAsync();

        await using (var setupConnection = new SqlConnection(database.ConnectionString))
        {
            await setupConnection.OpenAsync();

            await using var createBusinessTable = setupConnection.CreateCommand();
            createBusinessTable.CommandText = """
                CREATE TABLE [dbo].[BusinessWrites]
                (
                    [Id] int IDENTITY(1,1) NOT NULL PRIMARY KEY,
                    [Description] nvarchar(100) NOT NULL
                );
                """;
            await createBusinessTable.ExecuteNonQueryAsync();

            await using var createRejectingTrigger = setupConnection.CreateCommand();
            createRejectingTrigger.CommandText = """
                CREATE TRIGGER [notifications].[TR_OutboxMessages_RejectInsert]
                ON [notifications].[OutboxMessages]
                INSTEAD OF INSERT
                AS
                BEGIN
                    THROW 51000, 'Rejected by persistence integration test.', 1;
                END;
                """;
            await createRejectingTrigger.ExecuteNonQueryAsync();
        }

        var publisher = new SqlNotificationPublisher(
            new NotificationsOptions
            {
                SourceSystem = "FailureIsolationTests",
                ConnectionString = database.ConnectionString
            },
            NullLogger<SqlNotificationPublisher>.Instance);

        NotificationPublishResult publishResult;

        using (var scope = new TransactionScope(
            TransactionScopeOption.Required,
            new TransactionOptions
            {
                IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted
            },
            TransactionScopeAsyncFlowOption.Enabled))
        {
            await using var businessConnection = new SqlConnection(database.ConnectionString);
            await businessConnection.OpenAsync();

            await using var businessCommand = businessConnection.CreateCommand();
            businessCommand.CommandText = """
                INSERT INTO [dbo].[BusinessWrites] ([Description])
                VALUES (N'Sale committed independently.');
                """;
            await businessCommand.ExecuteNonQueryAsync();

            publishResult = await publisher.PublishAsync(
                new NotificationMessage
                {
                    Channel = NotificationChannel.Telegram,
                    Content = new TextContent("This write is rejected."),
                    IdempotencyKey = "rejected-outbox-write"
                });

            scope.Complete();
        }

        Assert.Equal(NotificationPublishStatus.Failed, publishResult.Status);
        Assert.Equal("OUTBOX_WRITE_FAILED", publishResult.ErrorCode);

        await using var verifyConnection = new SqlConnection(database.ConnectionString);
        await verifyConnection.OpenAsync();

        await using var verifyCommand = verifyConnection.CreateCommand();
        verifyCommand.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM [dbo].[BusinessWrites]),
                (SELECT COUNT(*) FROM [notifications].[OutboxMessages]);
            """;

        await using var reader = await verifyCommand.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal(0, reader.GetInt32(1));
    }
}
