using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Toptec.Notifications.Application.Enums;
using Toptec.Notifications.Infrastructure.Persistence.Entities;

namespace Toptec.Notifications.Infrastructure.Persistence.Configurations;

/// <summary>
/// Defines the SQL Server outbox entity mapping, indexes and lifecycle constraints.
/// </summary>
/// <remarks>
/// Numeric status and channel values, column lengths and index semantics must remain compatible with the publisher and migration scripts.
/// </remarks>
internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessageEntity>
{
    /// <summary>
    /// Applies the outbox table schema, column types, unique idempotency index, claim index and check constraints.
    /// </summary>
    /// <remarks>
    /// Changes to this mapping require a reviewed migration and coordinated SDK updates.
    /// </remarks>
    /// <param name="builder">EF Core entity builder for the OutboxMessageEntity mapping.</param>
    public void Configure(EntityTypeBuilder<OutboxMessageEntity> builder)
    {
        builder.ToTable("OutboxMessages", table =>
        {
            table.HasCheckConstraint("CK_OutboxMessages_Channel", "[Channel] BETWEEN 1 AND 4");
            table.HasCheckConstraint("CK_OutboxMessages_Status", "[Status] BETWEEN 1 AND 5");
            table.HasCheckConstraint("CK_OutboxMessages_AttemptCount", "[AttemptCount] >= 0");
            table.HasCheckConstraint("CK_OutboxMessages_PayloadVersion", "[PayloadVersion] > 0");
            table.HasCheckConstraint(
                "CK_OutboxMessages_Lease",
                "([Status] = 2 AND [LockToken] IS NOT NULL AND [LockedUntil] IS NOT NULL) OR ([Status] <> 2 AND [LockToken] IS NULL AND [LockedUntil] IS NULL)");
            table.HasCheckConstraint(
                "CK_OutboxMessages_RetrySchedule",
                "([Status] = 3 AND [NextAttemptAt] IS NOT NULL) OR ([Status] <> 3 AND [NextAttemptAt] IS NULL)");
        });

        builder.HasKey(message => message.Id).HasName("PK_OutboxMessages");
        builder.Property(message => message.Id).ValueGeneratedNever();

        builder.Property(message => message.SourceSystem)
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(message => message.Channel)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .IsRequired();

        builder.Property(message => message.Recipient).HasMaxLength(512);
        builder.Property(message => message.Payload).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(message => message.PayloadVersion).IsRequired();

        builder.Property(message => message.PayloadHash)
            .HasColumnType("char(64)")
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();

        builder.Property(message => message.IdempotencyKey)
            .HasMaxLength(256)
            .UseCollation("Latin1_General_100_BIN2")
            .IsRequired();

        builder.Property(message => message.CorrelationId).HasMaxLength(128);

        builder.Property(message => message.Status)
            .HasConversion<byte>()
            .HasColumnType("tinyint")
            .HasDefaultValue(NotificationOutboxStatus.Pending)
            .HasSentinel((NotificationOutboxStatus)0)
            .IsRequired();

        builder.Property(message => message.AttemptCount).HasDefaultValue(0).IsRequired();
        builder.Property(message => message.NextAttemptAt).HasColumnType("datetimeoffset(7)");
        builder.Property(message => message.LockedUntil).HasColumnType("datetimeoffset(7)");
        builder.Property(message => message.CreatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(message => message.UpdatedAt).HasColumnType("datetimeoffset(7)").IsRequired();
        builder.Property(message => message.SentAt).HasColumnType("datetimeoffset(7)");
        builder.Property(message => message.LastErrorCode).HasMaxLength(128);
        builder.Property(message => message.LastError).HasMaxLength(2048);
        builder.Property(message => message.ProviderMessageId).HasMaxLength(256);

        builder.HasIndex(message => new
        {
            message.SourceSystem,
            message.Channel,
            message.IdempotencyKey
        })
            .IsUnique()
            .HasDatabaseName("UX_OutboxMessages_Idempotency");

        builder.HasIndex(message => new
        {
            message.Status,
            message.NextAttemptAt,
            message.LockedUntil,
            message.CreatedAt,
            message.Id
        })
            .HasDatabaseName("IX_OutboxMessages_Claim");
    }
}
