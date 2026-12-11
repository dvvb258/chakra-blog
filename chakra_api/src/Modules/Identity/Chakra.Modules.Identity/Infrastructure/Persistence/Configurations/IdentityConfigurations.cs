using Chakra.Modules.Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Chakra.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>EF Core configuration for <see cref="User"/>.</summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", "identity");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Username).IsRequired().HasMaxLength(64);
        builder.Property(x => x.PasswordHash).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Nickname).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.Avatar).HasMaxLength(512);
        builder.Property(x => x.IsActive).HasDefaultValue(true);
        builder.Property(x => x.IsSuperAdmin).HasDefaultValue(false);
        builder.Property(x => x.TokenValidAfter).IsRequired();

        builder.HasIndex(x => x.Username)
            .IsUnique()
            .HasFilter("is_del = false");

        builder.HasIndex(x => x.Email)
            .IsUnique()
            .HasFilter("email IS NOT NULL AND is_del = false");
    }
}

/// <summary>EF Core configuration for <see cref="RefreshToken"/>.</summary>
public sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens", "identity");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.TokenHash).IsRequired().HasMaxLength(128);
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.FamilyId).IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.ReplacedByTokenHash).HasMaxLength(128);
        builder.Property(x => x.RevokeReason).HasMaxLength(128);
        builder.Property(x => x.Version).IsConcurrencyToken();

        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => x.FamilyId)
            .IsUnique()
            .HasFilter("revoked_at IS NULL");
        builder.HasIndex(x => new { x.UserId, x.FamilyId });
        builder.HasIndex(x => x.ExpiresAt);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core configuration for <see cref="Role"/>.</summary>
public sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", "identity");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).IsRequired().HasMaxLength(64);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Description).HasMaxLength(512);
        builder.Property(x => x.IsSystem).HasDefaultValue(false);

        builder.HasIndex(x => x.Code)
            .IsUnique()
            .HasFilter("is_del = false");
    }
}

/// <summary>EF Core configuration for <see cref="UserRole"/>.</summary>
public sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles", "identity");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.UserId, x.RoleId }).IsUnique();
        builder.HasIndex(x => x.RoleId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core configuration for <see cref="Menu"/>.</summary>
public sealed class MenuConfiguration : IEntityTypeConfiguration<Menu>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Menu> builder)
    {
        builder.ToTable("menus", "identity");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Code).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(128);
        builder.Property(x => x.Type).IsRequired();
        builder.Property(x => x.Path).HasMaxLength(256);
        builder.Property(x => x.Component).HasMaxLength(256);
        builder.Property(x => x.Icon).HasMaxLength(64);
        builder.Property(x => x.PermissionCode).HasMaxLength(128);
        builder.Property(x => x.IsVisible).HasDefaultValue(true);

        builder.HasIndex(x => x.Code)
            .IsUnique()
            .HasFilter("is_del = false");

        builder.HasIndex(x => new { x.ParentId, x.SortOrder });

        builder.HasOne<Menu>()
            .WithMany()
            .HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core configuration for <see cref="RoleMenu"/>.</summary>
public sealed class RoleMenuConfiguration : IEntityTypeConfiguration<RoleMenu>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RoleMenu> builder)
    {
        builder.ToTable("role_menus", "identity");
        builder.HasKey(x => x.Id);

        builder.HasIndex(x => new { x.RoleId, x.MenuId }).IsUnique();
        builder.HasIndex(x => x.MenuId);

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Menu>()
            .WithMany()
            .HasForeignKey(x => x.MenuId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>EF Core configuration for <see cref="RolePermission"/>.</summary>
public sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", "identity");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.PermissionCode).IsRequired().HasMaxLength(128);
        builder.HasIndex(x => new { x.RoleId, x.PermissionCode }).IsUnique();

        builder.HasOne<Role>()
            .WithMany()
            .HasForeignKey(x => x.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
