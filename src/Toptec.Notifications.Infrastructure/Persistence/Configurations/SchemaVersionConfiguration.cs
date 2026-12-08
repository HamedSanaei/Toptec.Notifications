using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Toptec.Notifications.Infrastructure.Persistence.Entities;

namespace Toptec.Notifications.Infrastructure.Persistence.Configurations;

internal sealed class SchemaVersionConfiguration : IEntityTypeConfiguration<SchemaVersionEntity>
{
    public void Configure(EntityTypeBuilder<SchemaVersionEntity> builder)
    {
        builder.ToTable("SchemaVersions");

        builder.HasKey(version => version.Component)
            .HasName("PK_SchemaVersions");

        builder.Property(version => version.Component)
            .HasMaxLength(128)
            .IsRequired();

        builder.Property(version => version.Version)
            .IsRequired();

        builder.Property(version => version.UpdatedAt)
            .HasColumnType("datetimeoffset(7)")
            .IsRequired();
    }
}
