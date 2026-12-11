using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.BuildingBlocks.Core.Options;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Infrastructure.Caching;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Application.Auth;
using Chakra.Modules.Identity.Application.Menus;
using Chakra.Modules.Identity.Application.Roles;
using Chakra.Modules.Identity.Application.Users;
using Chakra.Modules.Identity.Contracts;
using Chakra.Modules.Identity.Domain.Constants;
using Chakra.Modules.Identity.Domain.Entities;
using Chakra.Modules.Identity.Infrastructure.Persistence;
using Chakra.Modules.Identity.Infrastructure.Seeding;
using Chakra.Modules.Identity.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Chakra.Tests.Unit;

public class IdentityModuleTests
{
    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public void AdvanceBy(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class StubHostEnvironment(string environmentName = "Development") : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "Chakra.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class StubDistributedLock : IDistributedLock
    {
        private readonly SemaphoreSlim _semaphore = new(1, 1);

        public async Task<IAsyncDisposable?> TryAcquireAsync(string resourceKey, CancellationToken cancellationToken = default)
        {
            if (!await _semaphore.WaitAsync(0, cancellationToken))
            {
                return null;
            }

            return new LockHandle(_semaphore);
        }

        public async Task<IAsyncDisposable> AcquireAsync(string resourceKey, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            await _semaphore.WaitAsync(timeout, cancellationToken);
            return new LockHandle(_semaphore);
        }

        private sealed class LockHandle(SemaphoreSlim semaphore) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                semaphore.Release();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class StubCurrentUser(long userId = 1L, string username = "admin") : ICurrentUser
    {
        public long UserId => userId;

        public string Username => username;

        public bool IsAuthenticated => userId > 0;

        public bool IsInRole(string role) => false;
    }

    private sealed class SamplePermissionProvider : IPermissionDefinitionProvider
    {
        public IReadOnlyList<PermissionMetadata> GetPermissions() =>
        [
            new(IdentityPermissions.UserView, "View Users", "Identity"),
            new(IdentityPermissions.UserManage, "Manage Users", "Identity"),
            new("blog:post:view", "View Posts", "Blog"),
        ];
    }

    private sealed class SampleMenuProvider : IMenuSeedProvider
    {
        public IReadOnlyList<MenuSeedItem> GetMenuSeeds() =>
        [
            new("blog", null, "Blog", MenuType.Directory, "/blog", Icon: "book", SortOrder: 400),
            new("blog:posts", "blog", "Posts", MenuType.Page, "/blog/posts", "blog/posts/index", "file", "blog:post:view", 401),
        ];
    }

    private static (ServiceProvider Provider, MutableTimeProvider Time) BuildIdentityServices(string dbName)
    {
        var timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 10, 9, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterFromAssemblies([typeof(IUserLookupService).Assembly]);

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(timeProvider);
        services.AddSingleton<ICurrentUser>(new StubCurrentUser());
        services.AddMemoryCache();
        services.AddOptions<RedisOptions>();
        services.AddSingleton<ICacheService, MemoryCacheService>();
        services.AddSingleton(wakeupChannel);
        services.AddSingleton(registry);

        services.Configure<JwtOptions>(o =>
        {
            o.Issuer = "ChakraTest";
            o.Audience = "ChakraTest.Clients";
            o.Secret = "ChakraTest-Super-Secret-Signing-Key-At-Least-32-Chars";
            o.AccessTokenMinutes = 15;
            o.RefreshTokenDays = 7;
        });

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IDistributedLock, StubDistributedLock>();
        services.AddSingleton<IPermissionDefinitionProvider, IdentityPermissionProvider>();
        services.AddSingleton<IPermissionDefinitionProvider, SamplePermissionProvider>();
        services.AddSingleton<IMenuSeedProvider, IdentityMenuSeedProvider>();
        services.AddSingleton<IMenuSeedProvider, SampleMenuProvider>();

        services.AddScoped<DomainEventInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<OutboxSaveChangesInterceptor>();
        services.AddScoped<IUserAccessValidator, UserAccessValidator>();
        services.AddScoped<IPermissionChecker, PermissionChecker>();
        services.AddScoped<IIdentityCacheInvalidator, IdentityCacheInvalidator>();
        services.AddScoped<IUserLookupService, UserLookupService>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(IdentityModuleTests).Assembly));

        services.AddDbContext<IdentityDbContext>((sp, options) =>
        {
            options.UseInMemoryDatabase(dbName)
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventInterceptor>(),
                    sp.GetRequiredService<AuditableEntityInterceptor>(),
                    sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });

        return (services.BuildServiceProvider(), timeProvider);
    }

    [Fact]
    public void PasswordHasher_ShouldVerifyCorrectPassword_AndRejectInvalid()
    {
        var hasher = new PasswordHasher();
        var hash = hasher.HashPassword("Chakra@2026!");

        hasher.VerifyPassword("Chakra@2026!", hash).Should().BeTrue();
        hasher.VerifyPassword("wrong-password", hash).Should().BeFalse();
        hasher.VerifyPassword("Chakra@2026!", "corrupted-hash").Should().BeFalse();
    }

    [Fact]
    public async Task AuthFlow_LoginRefreshReuseDetectionLogoutAndDisable_ShouldRevokeAccessImmediately()
    {
        var (provider, timeProvider) = BuildIdentityServices($"auth-flow-{Guid.NewGuid()}");
        await using (provider)
        {
            long userId;
            using (var seedScope = provider.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var hasher = seedScope.ServiceProvider.GetRequiredService<IPasswordHasher>();
                var user = User.Create(
                    "alice",
                    hasher.HashPassword("Secret#1234"),
                    "Alice",
                    "alice@example.com",
                    null,
                    isSuperAdmin: false,
                    timeProvider.GetUtcNow());
                db.Users.Add(user);
                await db.SaveChangesAsync();
                userId = user.Id;
            }

            // 1. Login issues valid access + refresh tokens.
            string firstRefreshToken;
            DateTimeOffset firstTokenIssuedAt;
            using (var loginScope = provider.CreateScope())
            {
                var db = loginScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var hasher = loginScope.ServiceProvider.GetRequiredService<IPasswordHasher>();
                var tokenService = loginScope.ServiceProvider.GetRequiredService<ITokenService>();
                var accessValidator = loginScope.ServiceProvider.GetRequiredService<IUserAccessValidator>();

                firstTokenIssuedAt = timeProvider.GetUtcNow();
                var loginResult = await new LoginHandler(db, hasher, tokenService, timeProvider)
                    .Handle(new LoginCommand("alice", "Secret#1234"), CancellationToken.None);

                loginResult.IsSuccess.Should().BeTrue();
                firstRefreshToken = loginResult.Value.RefreshToken;
                (await accessValidator.ValidateAsync(userId, firstTokenIssuedAt)).Should().BeTrue();
            }

            // 2. Refresh rotates token cleanly.
            timeProvider.AdvanceBy(TimeSpan.FromSeconds(5));
            using (var refreshScope = provider.CreateScope())
            {
                var db = refreshScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var tokenService = refreshScope.ServiceProvider.GetRequiredService<ITokenService>();
                var invalidator = refreshScope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();

                var rotated = await new RefreshTokenHandler(db, tokenService, invalidator, timeProvider)
                    .Handle(new RefreshTokenCommand(firstRefreshToken), CancellationToken.None);

                rotated.IsSuccess.Should().BeTrue();
                rotated.Value.RefreshToken.Should().NotBe(firstRefreshToken);
            }

            // 3. Reusing the already-rotated firstRefreshToken triggers family revocation and invalidates JWTs.
            timeProvider.AdvanceBy(TimeSpan.FromSeconds(5));
            using (var reuseScope = provider.CreateScope())
            {
                var db = reuseScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var tokenService = reuseScope.ServiceProvider.GetRequiredService<ITokenService>();
                var invalidator = reuseScope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();
                var accessValidator = reuseScope.ServiceProvider.GetRequiredService<IUserAccessValidator>();

                var reused = await new RefreshTokenHandler(db, tokenService, invalidator, timeProvider)
                    .Handle(new RefreshTokenCommand(firstRefreshToken), CancellationToken.None);

                reused.IsFailure.Should().BeTrue();
                reused.ErrorCode.Should().Be("IDENTITY.REFRESH_TOKEN_REUSED");

                (await accessValidator.ValidateAsync(userId, firstTokenIssuedAt)).Should().BeFalse();
            }

            // 4. Disable user emits UserDisabledIntegrationEvent and blocks subsequent logins.
            timeProvider.AdvanceBy(TimeSpan.FromSeconds(5));
            using (var updateScope = provider.CreateScope())
            {
                var db = updateScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var invalidator = updateScope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();
                var checker = updateScope.ServiceProvider.GetRequiredService<IPermissionChecker>();
                var distributedLock = updateScope.ServiceProvider.GetRequiredService<IDistributedLock>();
                var superAdmin = User.Create(
                    "superadmin",
                    updateScope.ServiceProvider.GetRequiredService<IPasswordHasher>().HashPassword("Root#12345"),
                    "Super Admin",
                    null,
                    null,
                    isSuperAdmin: true,
                    timeProvider.GetUtcNow());
                db.Users.Add(superAdmin);
                await db.SaveChangesAsync();

                var handler = new UpdateUserHandler(db, new StubCurrentUser(superAdmin.Id), checker, invalidator, distributedLock, timeProvider);

                var disabled = await handler.Handle(
                    new UpdateUserCommand(userId, "Alice", "alice@example.com", null, IsActive: false, IsSuperAdmin: false),
                    CancellationToken.None);

                disabled.IsSuccess.Should().BeTrue();

                var outboxEvents = await db.OutboxMessages.Select(m => m.EventName).ToListAsync();
                outboxEvents.Should().Contain("identity.user_disabled.v1");

                var blockedLogin = await new LoginHandler(
                    db,
                    updateScope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
                    updateScope.ServiceProvider.GetRequiredService<ITokenService>(),
                    timeProvider).Handle(new LoginCommand("alice", "Secret#1234"), CancellationToken.None);

                blockedLogin.IsFailure.Should().BeTrue();
                blockedLogin.ErrorCode.Should().Be("IDENTITY.USER_DISABLED");
            }
        }
    }

    [Fact]
    public async Task SeedingAndRbacCacheInvalidation_ShouldSyncMenus_PreserveTitle_AndRefreshPermissions()
    {
        var (provider, timeProvider) = BuildIdentityServices($"rbac-{Guid.NewGuid()}");
        await using (provider)
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Identity:SeedAdmin:Username"] = "rootadmin",
                    ["Identity:SeedAdmin:Password"] = "Root#2026!",
                })
                .Build();

            // 1. Run IdentityDataSeeder twice to verify idempotency and preservation of admin-edited menu Title/SortOrder.
            long rootAdminId;
            using (var seedScope = provider.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var seeder = new IdentityDataSeeder(
                    db,
                    seedScope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
                    seedScope.ServiceProvider.GetServices<IMenuSeedProvider>(),
                    seedScope.ServiceProvider.GetServices<IPermissionDefinitionProvider>(),
                    config,
                    new StubHostEnvironment(Environments.Development),
                    timeProvider,
                    NullLogger<IdentityDataSeeder>.Instance);

                await seeder.SeedAsync();

                var blogPostsMenu = await db.Menus.SingleAsync(m => m.Code == "blog:posts");
                blogPostsMenu.Update(blogPostsMenu.ParentId, "Custom Articles Title", blogPostsMenu.Type, blogPostsMenu.Path, blogPostsMenu.Component, blogPostsMenu.Icon, blogPostsMenu.PermissionCode, 999, true);
                await db.SaveChangesAsync();

                // Second seed run must preserve Title="Custom Articles Title" and SortOrder=999.
                await seeder.SeedAsync();

                var reloaded = await db.Menus.AsNoTracking().SingleAsync(m => m.Code == "blog:posts");
                reloaded.Title.Should().Be("Custom Articles Title");
                reloaded.SortOrder.Should().Be(999);

                rootAdminId = await db.Users.Where(u => u.Username == "rootadmin").Select(u => u.Id).SingleAsync();
            }

            // 2. Create custom role + user, assign permission, check cache, revoke permission -> cache must update immediately.
            long roleId;
            long editorUserId;
            using (var setupScope = provider.CreateScope())
            {
                var db = setupScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var hasher = setupScope.ServiceProvider.GetRequiredService<IPasswordHasher>();
                var permProviders = setupScope.ServiceProvider.GetServices<IPermissionDefinitionProvider>();
                var invalidator = setupScope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();
                var checker = setupScope.ServiceProvider.GetRequiredService<IPermissionChecker>();
                var adminActor = new StubCurrentUser(rootAdminId, "rootadmin");

                var roleRes = await new CreateRoleHandler(db)
                    .Handle(new CreateRoleCommand("editor", "Content Editor", null), CancellationToken.None);
                roleId = roleRes.Value.Id;

                var userRes = await new CreateUserHandler(db, hasher, adminActor, checker, timeProvider)
                    .Handle(new CreateUserCommand("bob", "Editor#1234", "Bob", null, null, IsSuperAdmin: false, [roleId]), CancellationToken.None);
                editorUserId = userRes.Value.Id;

                await new AssignRolePermissionsHandler(db, permProviders, adminActor, checker, invalidator)
                    .Handle(new AssignRolePermissionsCommand(roleId, ["blog:post:view"]), CancellationToken.None);

                var postsMenu = await db.Menus.SingleAsync(m => m.Code == "blog:posts");
                await new AssignRoleMenusHandler(db, adminActor, checker)
                    .Handle(new AssignRoleMenusCommand(roleId, [postsMenu.Id]), CancellationToken.None);

                var initialPerms = await checker.GetUserPermissionsAsync(editorUserId);
                initialPerms.Should().Contain("blog:post:view");

                var profile = await new GetCurrentUserProfileHandler(db, checker, permProviders)
                    .Handle(new GetCurrentUserProfileQuery(editorUserId), CancellationToken.None);
                profile.IsSuccess.Should().BeTrue();
                profile.Value.Menus.Should().ContainSingle(m => m.Code == "blog");
                profile.Value.Menus[0].Children.Should().ContainSingle(m => m.Code == "blog:posts");

                // Revoke blog:post:view -> PermissionChecker cache must reflect removal immediately.
                await new AssignRolePermissionsHandler(db, permProviders, adminActor, checker, invalidator)
                    .Handle(new AssignRolePermissionsCommand(roleId, []), CancellationToken.None);

                var updatedPerms = await checker.GetUserPermissionsAsync(editorUserId);
                updatedPerms.Should().BeEmpty();
            }
        }
    }

    [Fact]
    public async Task RbacEscalationGuards_ShouldBlockNonSuperAdminEscalation_AndProtectLastSuperAdmin()
    {
        var (provider, timeProvider) = BuildIdentityServices($"rbac-guards-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var checker = scope.ServiceProvider.GetRequiredService<IPermissionChecker>();
            var invalidator = scope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();
            var distributedLock = scope.ServiceProvider.GetRequiredService<IDistributedLock>();
            var permProviders = scope.ServiceProvider.GetServices<IPermissionDefinitionProvider>();

            var superAdmin = User.Create("root", hasher.HashPassword("Root#12345"), "Root", null, null, isSuperAdmin: true, timeProvider.GetUtcNow());
            var userManager = User.Create("mgr", hasher.HashPassword("Mgr#12345"), "Manager", null, null, isSuperAdmin: false, timeProvider.GetUtcNow());
            var superRole = Role.Create(IdentityRoleCodes.SuperAdmin, "Super Admin", null, isSystem: true);
            var userRoleEntity = Role.Create(IdentityRoleCodes.User, "Standard User", null, isSystem: true);
            var mgrRole = Role.Create("user_mgr", "User Manager", null, isSystem: false);
            var highRole = Role.Create("role_mgr", "Role Manager", null, isSystem: false);

            db.Users.AddRange(superAdmin, userManager);
            db.Roles.AddRange(superRole, userRoleEntity, mgrRole, highRole);
            db.UserRoles.Add(UserRole.Create(userManager.Id, mgrRole.Id));
            db.RolePermissions.Add(RolePermission.Create(mgrRole.Id, IdentityPermissions.UserManage));
            db.RolePermissions.Add(RolePermission.Create(highRole.Id, IdentityPermissions.RoleManage));
            await db.SaveChangesAsync();

            var mgrActor = new StubCurrentUser(userManager.Id, userManager.Username);
            var superActor = new StubCurrentUser(superAdmin.Id, superAdmin.Username);

            // 1. Non-super-admin cannot create super-admin or bind super_admin / higher-privileged role.
            var createHandler = new CreateUserHandler(db, hasher, mgrActor, checker, timeProvider);
            (await createHandler.Handle(new CreateUserCommand("evil1", "Pass#1234", "Evil", null, null, IsSuperAdmin: true), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.FORBIDDEN_SUPER_ADMIN");
            (await createHandler.Handle(new CreateUserCommand("evil2", "Pass#1234", "Evil", null, null, IsSuperAdmin: false, [superRole.Id]), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.FORBIDDEN_SUPER_ADMIN_ROLE");
            (await createHandler.Handle(new CreateUserCommand("evil3", "Pass#1234", "Evil", null, null, IsSuperAdmin: false, [highRole.Id]), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.PRIVILEGE_ESCALATION");

            // 2. Non-super-admin cannot update/disable/delete super-admin or assign unowned permissions.
            var updateHandler = new UpdateUserHandler(db, mgrActor, checker, invalidator, distributedLock, timeProvider);
            (await updateHandler.Handle(new UpdateUserCommand(superAdmin.Id, "Root", null, null, false, true), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.FORBIDDEN_SUPER_ADMIN");
            (await updateHandler.Handle(new UpdateUserCommand(userManager.Id, "Mgr", null, null, true, true), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.FORBIDDEN_SUPER_ADMIN");

            var deleteHandler = new DeleteUserHandler(db, mgrActor, checker, invalidator, distributedLock, timeProvider);
            (await deleteHandler.Handle(new DeleteUserCommand(superAdmin.Id), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.FORBIDDEN_SUPER_ADMIN");

            var assignPermsHandler = new AssignRolePermissionsHandler(db, permProviders, mgrActor, checker, invalidator);
            (await assignPermsHandler.Handle(new AssignRolePermissionsCommand(superRole.Id, [IdentityPermissions.UserView]), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.SYSTEM_ROLE_LOCKED");
            (await assignPermsHandler.Handle(new AssignRolePermissionsCommand(userRoleEntity.Id, [IdentityPermissions.UserView]), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.SYSTEM_ROLE_LOCKED");
            (await assignPermsHandler.Handle(new AssignRolePermissionsCommand(mgrRole.Id, [IdentityPermissions.RoleManage]), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.PRIVILEGE_ESCALATION");

            // 3. Last active super-admin cannot be demoted or deleted even by super-admin.
            var superUpdateHandler = new UpdateUserHandler(db, superActor, checker, invalidator, distributedLock, timeProvider);
            (await superUpdateHandler.Handle(new UpdateUserCommand(superAdmin.Id, "Root", null, null, true, IsSuperAdmin: false), CancellationToken.None))
                .ErrorCode.Should().Be("IDENTITY.LAST_SUPER_ADMIN");

            // 4. Diff-based SetUserRoles preserves existing UserRole row ID when retaining a role.
            var existingUserRoleId = await db.UserRoles
                .Where(ur => ur.UserId == userManager.Id && ur.RoleId == mgrRole.Id)
                .Select(ur => ur.Id)
                .SingleAsync();

            var setRolesHandler = new SetUserRolesHandler(db, superActor, checker, invalidator);
            (await setRolesHandler.Handle(new SetUserRolesCommand(userManager.Id, [mgrRole.Id, highRole.Id]), CancellationToken.None))
                .IsSuccess.Should().BeTrue();
            var retainedUserRoleId = await db.UserRoles
                .Where(ur => ur.UserId == userManager.Id && ur.RoleId == mgrRole.Id)
                .Select(ur => ur.Id)
                .SingleAsync();
            retainedUserRoleId.Should().Be(existingUserRoleId);
        }
    }

    [Fact]
    public async Task SingleSessionLogout_MillisecondTokenAlignment_MenuCycle_AndSeedFailFast_ShouldWork()
    {
        var (provider, timeProvider) = BuildIdentityServices($"auth-edge-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
            var invalidator = scope.ServiceProvider.GetRequiredService<IIdentityCacheInvalidator>();
            var accessValidator = scope.ServiceProvider.GetRequiredService<IUserAccessValidator>();
            var permProviders = scope.ServiceProvider.GetServices<IPermissionDefinitionProvider>();
            var checker = scope.ServiceProvider.GetRequiredService<IPermissionChecker>();

            // 1. Sub-millisecond TokenValidAfter vs iat_ms must not cause immediate 401 on same-millisecond login.
            var subMsTime = new DateTimeOffset(2026, 12, 10, 9, 0, 0, 123, TimeSpan.Zero).AddTicks(7890);
            var user = User.Create("charlie", hasher.HashPassword("Pass#1234"), "Charlie", null, null, isSuperAdmin: false, subMsTime);
            db.Users.Add(user);
            await db.SaveChangesAsync();

            var issuedAtMs = DateTimeOffset.FromUnixTimeMilliseconds(subMsTime.ToUnixTimeMilliseconds());
            (await accessValidator.ValidateAsync(user.Id, issuedAtMs)).Should().BeTrue();

            // 2. Single-session logout must revoke only target family and NOT advance TokenValidAfter.
            var familyA = 1001L;
            var familyB = 1002L;
            var rawA = "refresh-session-a";
            var rawB = "refresh-session-b";
            db.RefreshTokens.AddRange(
                RefreshToken.Create(user.Id, familyA, tokenService.HashRefreshToken(rawA), subMsTime.AddDays(7), subMsTime),
                RefreshToken.Create(user.Id, familyB, tokenService.HashRefreshToken(rawB), subMsTime.AddDays(7), subMsTime));
            await db.SaveChangesAsync();

            var logoutHandler = new LogoutHandler(db, tokenService, invalidator, timeProvider);
            (await logoutHandler.Handle(new LogoutCommand(user.Id, rawA), CancellationToken.None)).IsSuccess.Should().BeTrue();

            var tokenA = await db.RefreshTokens.SingleAsync(rt => rt.FamilyId == familyA);
            var tokenB = await db.RefreshTokens.SingleAsync(rt => rt.FamilyId == familyB);
            tokenA.IsRevoked.Should().BeTrue();
            tokenB.IsRevoked.Should().BeFalse();
            (await accessValidator.ValidateAsync(user.Id, issuedAtMs)).Should().BeTrue();

            // 3. All-session logout (omitting refreshToken) revokes remaining tokens and advances TokenValidAfter.
            timeProvider.AdvanceBy(TimeSpan.FromSeconds(5));
            (await logoutHandler.Handle(new LogoutCommand(user.Id, null), CancellationToken.None)).IsSuccess.Should().BeTrue();
            (await db.RefreshTokens.SingleAsync(rt => rt.FamilyId == familyB)).IsRevoked.Should().BeTrue();
            (await accessValidator.ValidateAsync(user.Id, issuedAtMs)).Should().BeFalse();

            // 4. Menu cycle detection & permission code validation.
            var createMenuHandler = new CreateMenuHandler(db, permProviders);
            var badPerm = await createMenuHandler.Handle(
                new CreateMenuCommand("bad", null, "Bad", MenuType.Page, "/bad", null, null, "nonexistent:perm", 1, true),
                CancellationToken.None);
            badPerm.ErrorCode.Should().Be("IDENTITY.UNKNOWN_PERMISSION_CODE");

            var parentMenu = (await createMenuHandler.Handle(
                new CreateMenuCommand("parent", null, "Parent", MenuType.Directory, "/p", null, null, null, 1, true),
                CancellationToken.None)).Value;
            var childMenu = (await createMenuHandler.Handle(
                new CreateMenuCommand("child", parentMenu.Id, "Child", MenuType.Page, "/p/c", null, null, null, 2, false),
                CancellationToken.None)).Value;

            var updateMenuHandler = new UpdateMenuHandler(db, permProviders);
            var cycleRes = await updateMenuHandler.Handle(
                new UpdateMenuCommand(parentMenu.Id, childMenu.Id, "Parent", MenuType.Directory, "/p", null, null, null, 1, true),
                CancellationToken.None);
            cycleRes.ErrorCode.Should().Be("IDENTITY.MENU_CYCLE_DETECTED");

            var updatedMenu = await updateMenuHandler.Handle(
                new UpdateMenuCommand(childMenu.Id, parentMenu.Id, "Child Renamed", MenuType.Page, "/p/c", null, null, null, 2, false),
                CancellationToken.None);
            updatedMenu.IsSuccess.Should().BeTrue();
            updatedMenu.Value.SortOrder.Should().Be(2);
            updatedMenu.Value.IsVisible.Should().BeFalse();

            // 5. DeleteRoleHandler must clear cache after SaveChanges so permissions are not re-cached.
            var customRole = Role.Create("temp_role", "Temp");
            db.Roles.Add(customRole);
            db.UserRoles.Add(UserRole.Create(user.Id, customRole.Id));
            db.RolePermissions.Add(RolePermission.Create(customRole.Id, "blog:post:view"));
            await db.SaveChangesAsync();

            (await checker.GetUserPermissionsAsync(user.Id)).Should().Contain("blog:post:view");
            (await new DeleteRoleHandler(db, invalidator).Handle(new DeleteRoleCommand(customRole.Id), CancellationToken.None)).IsSuccess.Should().BeTrue();
            (await checker.GetUserPermissionsAsync(user.Id)).Should().BeEmpty();
        }
    }

    [Fact]
    public async Task IdentityDataSeeder_InProductionWithoutExplicitPassword_ShouldThrowFailFast()
    {
        var (provider, timeProvider) = BuildIdentityServices($"seed-prod-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var emptyConfig = new ConfigurationBuilder().AddInMemoryCollection().Build();

            var prodSeeder = new IdentityDataSeeder(
                db,
                scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
                scope.ServiceProvider.GetServices<IMenuSeedProvider>(),
                scope.ServiceProvider.GetServices<IPermissionDefinitionProvider>(),
                emptyConfig,
                new StubHostEnvironment(Environments.Production),
                timeProvider,
                NullLogger<IdentityDataSeeder>.Instance);

            var act = async () => await prodSeeder.SeedAsync();
            await act.Should().ThrowAsync<InvalidOperationException>();
        }
    }

    [Fact]
    public async Task IdentityDataSeeder_ShouldRespectDisabledFlagInDev_PreserveSoftDeletedMenus_AndPruneStaleRolePerms()
    {
        var (provider, timeProvider) = BuildIdentityServices($"seed-lifecycle-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var disabledConfig = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Identity:SeedAdmin:Enabled"] = "false",
                })
                .Build();

            var customRole = Role.Create("legacy", "Legacy Role");
            db.Roles.Add(customRole);
            db.RolePermissions.Add(RolePermission.Create(customRole.Id, "obsolete:permission:code"));
            await db.SaveChangesAsync();

            var seeder = new IdentityDataSeeder(
                db,
                scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
                scope.ServiceProvider.GetServices<IMenuSeedProvider>(),
                scope.ServiceProvider.GetServices<IPermissionDefinitionProvider>(),
                disabledConfig,
                new StubHostEnvironment(Environments.Development),
                timeProvider,
                NullLogger<IdentityDataSeeder>.Instance);

            await seeder.SeedAsync();

            // Enabled=false must skip admin seeding even in Development.
            (await db.Users.AnyAsync()).Should().BeFalse();

            // Obsolete permissions must be pruned across all roles.
            (await db.RolePermissions.AnyAsync(rp => rp.RoleId == customRole.Id)).Should().BeFalse();

            // Soft-deleted seed menu must stay soft-deleted on subsequent SeedAsync runs.
            var postsMenu = await db.Menus.SingleAsync(m => m.Code == "blog:posts");
            postsMenu.SoftDelete();
            await db.SaveChangesAsync();

            await seeder.SeedAsync();
            (await db.Menus.AnyAsync(m => m.Code == "blog:posts")).Should().BeFalse();
            (await db.Menus.IgnoreQueryFilters().SingleAsync(m => m.Code == "blog:posts")).IsDeleted.Should().BeTrue();
        }
    }
}
