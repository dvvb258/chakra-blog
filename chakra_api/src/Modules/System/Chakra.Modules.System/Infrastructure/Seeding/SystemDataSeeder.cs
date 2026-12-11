using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Common;
using Chakra.Modules.System.Application.Abstractions;
using Chakra.Modules.System.Domain.Constants;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.System.Infrastructure.Seeding;

/// <summary>
/// Idempotent startup data seeder initializing default system configurations, built-in roles,
/// default super-admin account, aggregated module navigation menus, and super-admin RBAC bindings.
/// </summary>
public sealed class SystemDataSeeder : IDataSeeder
{
    private readonly SystemDbContext _dbContext;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IEnumerable<IMenuSeedProvider> _menuProviders;
    private readonly IEnumerable<IPermissionDefinitionProvider> _permissionProviders;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _hostEnvironment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SystemDataSeeder> _logger;

    /// <inheritdoc />
    public int Order => 10;

    /// <summary>
    /// Initializes a new instance of the <see cref="SystemDataSeeder"/> class.
    /// </summary>
    /// <param name="dbContext">System DbContext.</param>
    /// <param name="passwordHasher">Password hashing service.</param>
    /// <param name="menuProviders">Registered module menu seed providers.</param>
    /// <param name="permissionProviders">Registered module permission definition providers.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <param name="hostEnvironment">Host environment used to gate development-only default credentials.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    public SystemDataSeeder(
        SystemDbContext dbContext,
        IPasswordHasher passwordHasher,
        IEnumerable<IMenuSeedProvider> menuProviders,
        IEnumerable<IPermissionDefinitionProvider> permissionProviders,
        IConfiguration configuration,
        IHostEnvironment hostEnvironment,
        TimeProvider timeProvider,
        ILogger<SystemDataSeeder> logger)
    {
        _dbContext = dbContext;
        _passwordHasher = passwordHasher;
        _menuProviders = menuProviders;
        _permissionProviders = permissionProviders;
        _configuration = configuration;
        _hostEnvironment = hostEnvironment;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await EnsureDefaultConfigsAsync(cancellationToken);
        var superAdminRole = await EnsureBuiltInRolesAsync(cancellationToken);
        await EnsureDefaultSuperAdminAsync(superAdminRole.Id, cancellationToken);
        var validPermissions = IdentityAuthorityGuard.CollectPermissionCodes(_permissionProviders);
        var allMenus = await SyncMenusAsync(validPermissions, cancellationToken);
        await SyncPermissionBindingsAsync(superAdminRole.Id, allMenus, validPermissions, cancellationToken);
    }

    private async Task EnsureDefaultConfigsAsync(CancellationToken cancellationToken)
    {
        var defaults = new[]
        {
            SystemConfig.Create("site.name", "ChakraCore", "general", "Default system display name.", isPublic: true),
            SystemConfig.Create("site.initialized", "true", "general", "Indicates system baseline initialization.", isPublic: true),
        };

        var keys = defaults.Select(d => d.Key).ToArray();
        var existingKeys = await _dbContext.SystemConfigs
            .Where(x => keys.Contains(x.Key))
            .Select(x => x.Key)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var toInsert = defaults.Where(d => !existingKeys.Contains(d.Key)).ToList();
        if (toInsert.Count == 0)
        {
            return;
        }

        // Initial seed data should not emit business integration events on first-time provisioning.
        foreach (var item in toInsert)
        {
            item.ClearIntegrationEvents();
        }

        _dbContext.SystemConfigs.AddRange(toInsert);
        await _dbContext.SaveChangesAsync(cancellationToken);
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
        var seedEnabled = _configuration.GetValue<bool?>("Identity:SeedAdmin:Enabled");
        if (seedEnabled == false)
        {
            _logger.LogInformation("Default super-admin seeding is disabled via Identity:SeedAdmin:Enabled=false.");
            return;
        }

        if (await _dbContext.Users.AnyAsync(u => u.IsSuperAdmin && u.IsActive, cancellationToken))
        {
            return;
        }

        var username = (_configuration["Identity:SeedAdmin:Username"] ?? "admin").Trim().ToLowerInvariant();
        if (await _dbContext.Users.IgnoreQueryFilters().AnyAsync(u => u.Username == username, cancellationToken))
        {
            throw new InvalidOperationException(
                $"Cannot seed default super-admin because username '{username}' already exists without active super-admin privileges.");
        }

        var configuredPassword = _configuration["Identity:SeedAdmin:Password"];
        var email = _configuration["Identity:SeedAdmin:Email"];

        string password;
        if (string.IsNullOrWhiteSpace(configuredPassword) || ConfigurationSecrets.IsPlaceholder(configuredPassword))
        {
            if (!_hostEnvironment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "Identity:SeedAdmin:Password must be explicitly configured (or Identity:SeedAdmin:Enabled set to false) outside Development before seeding.");
            }

            password = "Chakra@2026!";
            _logger.LogWarning(
                "Seeding Development default super-admin '{Username}' with local template password. Override Identity:SeedAdmin:Password for non-local use.",
                username);
        }
        else
        {
            if (!_hostEnvironment.IsDevelopment() && configuredPassword.Length < 8)
            {
                throw new InvalidOperationException(
                    "Identity:SeedAdmin:Password must be at least 8 characters long outside Development.");
            }

            password = configuredPassword;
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

    private async Task<List<Menu>> SyncMenusAsync(
        IReadOnlySet<string> validPermissions,
        CancellationToken cancellationToken)
    {
        var rawSeeds = _menuProviders.SelectMany(p => p.GetMenuSeeds()).ToList();
        var duplicateCode = rawSeeds
            .GroupBy(m => m.Code.Trim(), StringComparer.Ordinal)
            .FirstOrDefault(g => g.Count() > 1)?.Key;

        if (duplicateCode is not null)
        {
            throw new InvalidOperationException($"Duplicate menu seed code '{duplicateCode}' detected across IMenuSeedProvider registrations.");
        }

        var seedByCode = rawSeeds.ToDictionary(m => m.Code.Trim(), StringComparer.Ordinal);
        var allExistingMenus = await _dbContext.Menus
            .IgnoreQueryFilters()
            .ToListAsync(cancellationToken);

        // Prefer active rows over soft-deleted tombstones if an admin deleted and recreated the same Code.
        var existingMenus = allExistingMenus
            .GroupBy(m => m.Code, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(m => m.IsDeleted).ThenByDescending(m => m.Id).First(),
                StringComparer.Ordinal);

        ValidateMenuSeedHierarchy(rawSeeds, seedByCode, existingMenus, validPermissions);

        // Pass 1: create missing menus first so all codes receive Snowflake IDs before resolving ParentId links.
        foreach (var seed in rawSeeds)
        {
            var code = seed.Code.Trim();
            if (!existingMenus.ContainsKey(code))
            {
                var menu = Menu.Create(
                    code,
                    parentId: null,
                    seed.Title,
                    seed.Type,
                    seed.Path,
                    seed.Component,
                    seed.Icon,
                    seed.PermissionCode,
                    seed.SortOrder);

                _dbContext.Menus.Add(menu);
                existingMenus[code] = menu;
            }
        }

        // Pass 2: synchronize non-deleted seed menus without resurrecting admin-deleted tombstones or overwriting Title/SortOrder.
        foreach (var seed in rawSeeds)
        {
            var code = seed.Code.Trim();
            var menu = existingMenus[code];
            if (menu.IsDeleted)
            {
                continue;
            }

            long? parentId = null;
            if (!string.IsNullOrWhiteSpace(seed.ParentCode))
            {
                var parent = existingMenus[seed.ParentCode.Trim()];
                parentId = parent.IsDeleted ? null : parent.Id;
            }

            menu.SyncStructureFromSeed(
                parentId,
                seed.Type,
                seed.Path,
                seed.Component,
                seed.Icon,
                seed.PermissionCode);
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
        return existingMenus.Values.Where(m => !m.IsDeleted).ToList();
    }

    private static void ValidateMenuSeedHierarchy(
        List<MenuSeedItem> seedItems,
        Dictionary<string, MenuSeedItem> seedByCode,
        Dictionary<string, Menu> existingMenus,
        IReadOnlySet<string> validPermissions)
    {
        const int maxSeedDepth = 32;

        foreach (var seed in seedItems)
        {
            if (!string.IsNullOrWhiteSpace(seed.PermissionCode)
                && !validPermissions.Contains(seed.PermissionCode.Trim()))
            {
                throw new InvalidOperationException(
                    $"Menu seed '{seed.Code}' references unknown permission code '{seed.PermissionCode}'.");
            }

            if (!string.IsNullOrWhiteSpace(seed.ParentCode))
            {
                var parentCode = seed.ParentCode.Trim();
                if (!seedByCode.ContainsKey(parentCode) && !existingMenus.ContainsKey(parentCode))
                {
                    throw new InvalidOperationException(
                        $"Menu seed '{seed.Code}' references missing ParentCode '{parentCode}'.");
                }
            }
        }

        var parentMap = seedItems.ToDictionary(
            m => m.Code.Trim(),
            m => string.IsNullOrWhiteSpace(m.ParentCode) ? null : m.ParentCode.Trim(),
            StringComparer.Ordinal);

        foreach (var code in parentMap.Keys)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal) { code };
            var current = parentMap[code];
            var depth = 0;

            while (current is not null)
            {
                if (!visited.Add(current))
                {
                    throw new InvalidOperationException($"Cyclic menu seed hierarchy detected involving menu code '{current}'.");
                }

                if (++depth > maxSeedDepth)
                {
                    throw new InvalidOperationException($"Menu seed hierarchy depth exceeds maximum of {maxSeedDepth} levels at '{code}'.");
                }

                current = parentMap.GetValueOrDefault(current);
            }
        }
    }

    private async Task SyncPermissionBindingsAsync(
        long superAdminRoleId,
        List<Menu> activeMenus,
        IReadOnlySet<string> validPermissions,
        CancellationToken cancellationToken)
    {
        // Only synchronize the built-in super_admin role; preserve custom role permissions when optional modules are temporarily disabled.
        var existingSuperPermissions = await _dbContext.RolePermissions
            .Where(rp => rp.RoleId == superAdminRoleId)
            .ToListAsync(cancellationToken);

        foreach (var stalePerm in existingSuperPermissions.Where(rp => !validPermissions.Contains(rp.PermissionCode)))
        {
            _dbContext.RolePermissions.Remove(stalePerm);
        }

        var existingSuperCodes = existingSuperPermissions
            .Where(rp => validPermissions.Contains(rp.PermissionCode))
            .Select(rp => rp.PermissionCode)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var code in validPermissions)
        {
            if (!existingSuperCodes.Contains(code))
            {
                _dbContext.RolePermissions.Add(RolePermission.Create(superAdminRoleId, code));
            }
        }

        var validMenuIds = activeMenus.Select(m => m.Id).ToHashSet();
        var existingRoleMenus = await _dbContext.RoleMenus
            .Where(rm => rm.RoleId == superAdminRoleId)
            .ToListAsync(cancellationToken);

        var existingMenuIds = existingRoleMenus.Select(rm => rm.MenuId).ToHashSet();

        foreach (var stale in existingRoleMenus.Where(rm => !validMenuIds.Contains(rm.MenuId)))
        {
            _dbContext.RoleMenus.Remove(stale);
        }

        foreach (var menu in activeMenus)
        {
            if (!existingMenuIds.Contains(menu.Id))
            {
                _dbContext.RoleMenus.Add(RoleMenu.Create(superAdminRoleId, menu.Id));
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
