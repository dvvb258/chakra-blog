using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.Modules.Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Chakra.Modules.Identity.Infrastructure.Persistence;

/// <summary>
/// Identity module <see cref="ModuleDbContext"/> owning the <c>identity</c> schema.
/// </summary>
public sealed class IdentityDbContext : ModuleDbContext
{
    /// <inheritdoc />
    public override string Schema => "identity";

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
    /// Initializes a new instance of the <see cref="IdentityDbContext"/> class.
    /// </summary>
    /// <param name="options">Configured DbContext options.</param>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options)
    {
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
