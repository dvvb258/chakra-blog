using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Infrastructure.Caching;
using Chakra.Modules.Identity.Application.Abstractions;
using Chakra.Modules.Identity.Application.Auth;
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

    private sealed class StubCurrentUser(long userId = 1L) : ICurrentUser
    {
        public long UserId => userId;

        public string Username => "admin";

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
            new("identity", null, "Identity", MenuType.Directory, "/identity", Icon: "shield", SortOrder: 300),
            new("identity:users", "identity", "Users", MenuType.Page, "/identity/users", "identity/users/index", "users", IdentityPermissions.UserView, 301),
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

        services.Configure<IdentityJwtOptions>(o =>
        {
            o.Issuer = "ChakraTest";
            o.Audience = "ChakraTest.Clients";
            o.Secret = "ChakraTest-Super-Secret-Signing-Key-At-Least-32-Chars";
            o.AccessTokenMinutes = 15;
            o.RefreshTokenDays = 7;
        });

        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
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
                var handler = new UpdateUserHandler(db, new StubCurrentUser(999L), invalidator, timeProvider);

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
            using (var seedScope = provider.CreateScope())
            {
                var db = seedScope.ServiceProvider.GetRequiredService<IdentityDbContext>();
                var seeder = new IdentityDataSeeder(
                    db,
                    seedScope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
                    seedScope.ServiceProvider.GetServices<IMenuSeedProvider>(),
                    seedScope.ServiceProvider.GetServices<IPermissionDefinitionProvider>(),
                    config,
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

                var roleRes = await new CreateRoleHandler(db)
                    .Handle(new CreateRoleCommand("editor", "Content Editor", null), CancellationToken.None);
                roleId = roleRes.Value.Id;

                var userRes = await new CreateUserHandler(db, hasher, timeProvider)
                    .Handle(new CreateUserCommand("bob", "Editor#1234", "Bob", null, null, IsSuperAdmin: false, [roleId]), CancellationToken.None);
                editorUserId = userRes.Value.Id;

                await new AssignRolePermissionsHandler(db, permProviders, invalidator)
                    .Handle(new AssignRolePermissionsCommand(roleId, ["blog:post:view"]), CancellationToken.None);

                var postsMenu = await db.Menus.SingleAsync(m => m.Code == "blog:posts");
                await new AssignRoleMenusHandler(db)
                    .Handle(new AssignRoleMenusCommand(roleId, [postsMenu.Id]), CancellationToken.None);

                var initialPerms = await checker.GetUserPermissionsAsync(editorUserId);
                initialPerms.Should().Contain("blog:post:view");

                var profile = await new GetCurrentUserProfileHandler(db, checker, permProviders)
                    .Handle(new GetCurrentUserProfileQuery(editorUserId), CancellationToken.None);
                profile.IsSuccess.Should().BeTrue();
                profile.Value.Menus.Should().ContainSingle(m => m.Code == "blog");
                profile.Value.Menus[0].Children.Should().ContainSingle(m => m.Code == "blog:posts");

                // Revoke blog:post:view -> PermissionChecker cache must reflect removal immediately.
                await new AssignRolePermissionsHandler(db, permProviders, invalidator)
                    .Handle(new AssignRolePermissionsCommand(roleId, []), CancellationToken.None);

                var updatedPerms = await checker.GetUserPermissionsAsync(editorUserId);
                updatedPerms.Should().BeEmpty();
            }
        }
    }
}
