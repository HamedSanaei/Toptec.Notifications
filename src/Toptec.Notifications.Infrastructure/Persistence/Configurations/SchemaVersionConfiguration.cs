using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Toptec.Notifications.Infrastructure.Persistence.Entities;

namespace Toptec.Notifications.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the schema version marker used by runtime compatibility checks.
/// </summary>
internal sealed class SchemaVersionConfiguration : IEntityTypeConfiguration<SchemaVersionEntity>
{
    /// <summary>
    /// Configures the schema-version table, component key and column constraints.
    /// </summary>
    /// <remarks>
    /// Keep the version marker synchronized with externally applied migrations.
    /// </remarks>
    /// <param name="builder">EF Core entity builder for the SchemaVersionEntity mapping.</param>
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
