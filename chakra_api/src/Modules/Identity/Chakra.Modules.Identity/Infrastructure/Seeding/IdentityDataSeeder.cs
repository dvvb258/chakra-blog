using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Domain.Constants;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Identity.Infrastructure.Seeding;

/// <summary>
/// Idempotent startup data seeder initializing built-in roles, default super-admin account,
/// aggregated module navigation menus, and super-admin RBAC bindings.
/// </summary>
public sealed class IdentityDataSeeder : IDataSeeder
{
    private readonly IdentityDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IEnumerable<IMenuSeedProvider> _menuProviders;
    private readonly IEnumerable<IPermissionDefinitionProvider> _permissionProviders;
    private readonly IConfiguration _configuration;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityDataSeeder> _logger;

    /// <inheritdoc />
    public int Order => 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityDataSeeder"/> class.
    /// </summary>
    /// <param name="dbContext">Identity DbContext.</param>
    /// <param name="passwordHasher">Password hashing service.</param>
    /// <param name="menuProviders">Registered module menu seed providers.</param>
    /// <param name="permissionProviders">Registered module permission definition providers.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public IdentityDataSeeder(
        IdentityDbContext dbContext,
        IPasswordHasher passwordHasher,
        IEnumerable<IMenuSeedProvider> menuProviders,
        IEnumerable<IPermissionDefinitionProvider> permissionProviders,
        IConfiguration configuration,
        TimeProvider timeProvider,
        ILogger<IdentityDataSeeder> logger)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _menuProviders = menuProviders;
        _permissionProviders = permissionProviders;
        _configuration = configuration;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var superAdminRole = await EnsureBuiltInRolesAsync(cancellationToken);
        await EnsureDefaultSuperAdminAsync(superAdminRole.Id, cancellationToken);
        var allMenus = await SyncMenusAsync(cancellationToken);
        await SyncSuperAdminBindingsAsync(superAdminRole.Id, allMenus, cancellationToken);
    }

    private async Task<Role> EnsureBuiltInRolesAsync(CancellationToken cancellationToken)
    {
        var existingRoles = await _dbContext.Roles
            .Where(r => r.Code == IdentityRoleCodes.SuperAdmin || r.Code == IdentityRoleCodes.User)
            .ToListAsync(cancellationToken);

        var superAdminRole = existingRoles.FirstOrDefault(r => r.Code == IdentityRoleCodes.SuperAdmin);
        if (superAdminRole is null)
        {
            superAdminRole = Role.Create(
                IdentityRoleCodes.SuperAdmin,
                "Super Administrator",
                "Built-in unrestricted system administrator role.",
                isSystem: true);
            _dbContext.Roles.Add(superAdminRole);
        }

        if (existingRoles.All(r => r.Code != IdentityRoleCodes.User))
        {
            _dbContext.Roles.Add(Role.Create(
                IdentityRoleCodes.User,
                "Standard User",
                "Default authenticated user role.",
                isSystem: true));
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return superAdminRole;
    }

    private async Task EnsureDefaultSuperAdminAsync(long superAdminRoleId, CancellationToken cancellationToken)
    {
        var hasUsers = await _dbContext.Users.AnyAsync(cancellationToken);
        if (hasUsers)
        {
            return;
        }

        var username = _configuration["Identity:SeedAdmin:Username"] ?? "admin";
        var password = _configuration["Identity:SeedAdmin:Password"] ?? "Chakra@2026!";
        var email = _configuration["Identity:SeedAdmin:Email"];

        if (string.IsNullOrWhiteSpace(_configuration["Identity:SeedAdmin:Password"]))
        {
            _logger.LogWarning(
                "Seeding default super-admin '{Username}' with template password. Change it immediately or override Identity:SeedAdmin:Password.",
                username);
        }

        var admin = User.Create(
            username,
            _passwordHasher.HashPassword(password),
            "Administrator",
            email,
            avatar: null,
            isSuperAdmin: true,
            _timeProvider.GetUtcNow());

        // Startup bootstrap seed should not emit user-created integration events.
        admin.ClearIntegrationEvents();

        _dbContext.Users.Add(admin);
        _dbContext.UserRoles.Add(UserRole.Create(admin.Id, superAdminRoleId));
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<List<Menu>> SyncMenusAsync(CancellationToken cancellationToken)
    {
        var seedItems = _menuProviders
            .SelectMany(p => p.GetMenuSeeds())
            .GroupBy(m => m.Code, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();

        var existingMenus = await _dbContext.Menus.ToDictionaryAsync(m => m.Code, StringComparer.Ordinal, cancellationToken);

        // Pass 1: create missing menus first so all codes receive Snowflake IDs before resolving ParentId links.
        foreach (var seed in seedItems)
        {
            if (!existingMenus.ContainsKey(seed.Code))
            {
                var menu = Menu.Create(
                    seed.Code,
                    parentId: null,
                    seed.Title,
                    seed.Type,
                    seed.Path,
                    seed.Component,
                    seed.Icon,
                    seed.PermissionCode,
                    seed.SortOrder);

                _dbContext.Menus.Add(menu);
                existingMenus[seed.Code] = menu;
            }
        }

        // Pass 2: synchronize structural relationships & metadata without overwriting admin-edited Title/SortOrder.
        foreach (var seed in seedItems)
        {
            var menu = existingMenus[seed.Code];
            long? parentId = !string.IsNullOrWhiteSpace(seed.ParentCode) && existingMenus.TryGetValue(seed.ParentCode, out var parent)
                ? parent.Id
                : null;

            menu.SyncStructureFromSeed(
                parentId,
                seed.Type,
                seed.Path,
                seed.Component,
                seed.Icon,
                seed.PermissionCode);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return existingMenus.Values.ToList();
    }

    private async Task SyncSuperAdminBindingsAsync(
        long superAdminRoleId,
        List<Menu> allMenus,
        CancellationToken cancellationToken)
    {
        var allPermissions = _permissionProviders
            .SelectMany(p => p.GetPermissions())
            .Select(p => p.Code)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var existingPermissions = await _dbContext.RolePermissions
            .Where(rp => rp.RoleId == superAdminRoleId)
            .Select(rp => rp.PermissionCode)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        foreach (var code in allPermissions)
        {
            if (!existingPermissions.Contains(code))
            {
                _dbContext.RolePermissions.Add(RolePermission.Create(superAdminRoleId, code));
            }
        }

        var existingMenuIds = await _dbContext.RoleMenus
            .Where(rm => rm.RoleId == superAdminRoleId)
            .Select(rm => rm.MenuId)
            .ToHashSetAsync(cancellationToken);

        foreach (var menu in allMenus)
        {
            if (!existingMenuIds.Contains(menu.Id))
            {
                _dbContext.RoleMenus.Add(RoleMenu.Create(superAdminRoleId, menu.Id));
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
