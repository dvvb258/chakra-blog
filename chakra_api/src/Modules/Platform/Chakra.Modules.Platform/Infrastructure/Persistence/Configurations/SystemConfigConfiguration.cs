using Chakra.Modules.Platform.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Chakra.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF Core configuration for <see cref="SystemConfig"/> in <c>platform.system_configs</c>.
/// </summary>
public sealed class SystemConfigConfiguration : IEntityTypeConfiguration<SystemConfig>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SystemConfig> builder)
    {
        builder.ToTable("system_configs", "platform");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Key)
            .IsRequired()
            .HasMaxLength(128);

        builder.Property(x => x.Value)
            .IsRequired()
            .HasMaxLength(4000);

        builder.Property(x => x.Group)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.Description)
            .HasMaxLength(512);

        builder.Property(x => x.IsPublic)
            .HasDefaultValue(false);

        // Partial unique index ensures soft-deleted keys can be reused cleanly.
        builder.HasIndex(x => x.Key)
            .IsUnique()
            .HasFilter("is_del = false");

        builder.HasIndex(x => new { x.Group, x.IsPublic });
    }
}
