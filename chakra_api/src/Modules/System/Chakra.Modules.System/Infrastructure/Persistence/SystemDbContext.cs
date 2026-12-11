using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.Modules.System.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.System.Infrastructure.Persistence;

/// <summary>
/// Unified System kernel <see cref="ModuleDbContext"/> owning the <c>system</c> schema:
/// identity/RBAC entities, system configurations, and the shared <c>system.outbox_messages</c> table.
/// </summary>
public sealed class SystemDbContext : ModuleDbContext
{
    /// <inheritdoc />
    public override string Schema => "system";

    /// <inheritdoc />
    protected override bool OwnsOutboxTable => true;

    /// <summary>System configuration entries.</summary>
    public DbSet<SystemConfig> SystemConfigs => Set<SystemConfig>();

    /// <summary>User accounts.</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>Rotating refresh tokens.</summary>
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    /// <summary>RBAC roles.</summary>
    public DbSet<Role> Roles => Set<Role>();

    /// <summary>User-role assignments.</summary>
    public DbSet<UserRole> UserRoles => Set<UserRole>();

    /// <summary>Navigation menus and action nodes.</summary>
    public DbSet<Menu> Menus => Set<Menu>();

    /// <summary>Role-menu bindings.</summary>
    public DbSet<RoleMenu> RoleMenus => Set<RoleMenu>();

    /// <summary>Role-permission grants.</summary>
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    /// <summary>
    /// Initializes a new instance of the <see cref="SystemDbContext"/> class.
    /// </summary>
    /// <param name="options">Configured DbContext options.</param>
    public SystemDbContext(DbContextOptions<SystemDbContext> options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SystemDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
