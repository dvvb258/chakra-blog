using Chakra.ApiHost.Extensions;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Logging;
using Chakra.Modules.System;
using Chakra.Modules.System.Application.Auth;
using Chakra.Modules.System.Domain.Entities;
using Chakra.Modules.System.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Chakra.Tests.Unit;

public sealed class ModuleCatalogTests
{
    private sealed class FakeOrderModule : IChakraModule
    {
        public string Name => "Order";

        public string Schema => "order";

        public int Order => 100;

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }
    }

    private sealed class FakeCrmModule : IChakraModule
    {
        public string Name => "Crm";

        public string Schema => "crm";

        public int Order => 110;

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
        }
    }

    private sealed class StubPermissionProvider(params PermissionMetadata[] items) : IPermissionDefinitionProvider
    {
        public IReadOnlyList<PermissionMetadata> GetPermissions() => items;
    }

    private sealed class StubPermissionChecker(params string[] granted) : IPermissionChecker
    {
        public Task<bool> HasPermissionAsync(long userId, string permissionCode, CancellationToken cancellationToken = default)
            => Task.FromResult(granted.Contains(permissionCode, StringComparer.Ordinal));

        public Task<IReadOnlySet<string>> GetUserPermissionsAsync(long userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlySet<string>>(granted.ToHashSet(StringComparer.Ordinal));
    }

    [Fact]
    public void DiscoverCandidateModules_ShouldDiscoverBuiltInCoreModules()
    {
        var candidates = ModuleCatalog.DiscoverCandidateModules();

        candidates.Select(m => m.Name).Should().ContainInOrder("System", "Logging");
        candidates.Where(m => m.IsCore).Select(m => m.Name).Should().BeEquivalentTo(["System", "Logging"]);
    }

    [Fact]
    public void SelectActiveModules_ShouldMountAllBusinessModules_WhenUnrestricted()
    {
        IChakraModule[] candidates =
        [
            new SystemModule(),
            new LoggingModule(),
            new FakeOrderModule(),
            new FakeCrmModule(),
        ];

        var configuration = new ConfigurationBuilder().Build();
        var active = ModuleCatalog.SelectActiveModules(candidates, configuration);

        active.Select(m => m.Name).Should().ContainInOrder("System", "Logging", "Order", "Crm");
    }

    [Fact]
    public void SelectActiveModules_ShouldNeverDisableCoreModules_AndFilterBusinessModules()
    {
        IChakraModule[] candidates =
        [
            new SystemModule(),
            new LoggingModule(),
            new FakeOrderModule(),
            new FakeCrmModule(),
        ];

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Modules:Enabled:0"] = "order",
            })
            .Build();

        var active = ModuleCatalog.SelectActiveModules(candidates, configuration);
        var catalog = new ModuleCatalog(active);

        catalog.Modules.Select(m => m.Name).Should().ContainInOrder("System", "Logging", "Order");
        catalog.IsEnabled("System").Should().BeTrue();
        catalog.IsEnabled("Logging").Should().BeTrue();
        catalog.IsEnabled("Order").Should().BeTrue();
        catalog.IsEnabled("Crm").Should().BeFalse();
    }

    [Fact]
    public void SelectActiveModules_ShouldSupportCoreOnlyMode_WhenRestrictBusinessModulesIsTrue()
    {
        IChakraModule[] candidates =
        [
            new SystemModule(),
            new LoggingModule(),
            new FakeOrderModule(),
        ];

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Modules:RestrictBusinessModules"] = "true",
            })
            .Build();

        var active = ModuleCatalog.SelectActiveModules(candidates, configuration);

        active.Select(m => m.Name).Should().ContainInOrder("System", "Logging");
    }

    [Fact]
    public async Task GetCurrentUserProfile_ShouldHideMenusFromDisabledModules_AndExposeActiveModules()
    {
        var dbOptions = new DbContextOptionsBuilder<SystemDbContext>()
            .UseInMemoryDatabase($"profile-module-filter-{Guid.NewGuid()}")
            .Options;

        await using var db = new SystemDbContext(dbOptions);

        var admin = User.Create("root", "hash", "Root", null, null, isSuperAdmin: true, DateTimeOffset.UtcNow);
        db.Users.Add(admin);

        var activeDir = Menu.Create("sys", null, "System", MenuType.Directory, "/sys", null, null, null, 1);
        var disabledDir = Menu.Create("crm", null, "CRM", MenuType.Directory, "/crm", null, null, null, 2);
        db.Menus.AddRange(activeDir, disabledDir);
        await db.SaveChangesAsync();

        var activePage = Menu.Create("sys:users", activeDir.Id, "Users", MenuType.Page, "/sys/users", "sys/users", null, "identity:user:view", 1);
        var disabledPage = Menu.Create("crm:leads", disabledDir.Id, "Leads", MenuType.Page, "/crm/leads", "crm/leads", null, "crm:lead:view", 1);
        db.Menus.AddRange(activePage, disabledPage);
        await db.SaveChangesAsync();

        var activePermissions = new StubPermissionProvider(
            new PermissionMetadata("identity:user:view", "View Users", "System"));
        var catalog = new ModuleCatalog([new SystemModule(), new LoggingModule()]);

        var handler = new GetCurrentUserProfileHandler(
            db,
            new StubPermissionChecker(),
            [activePermissions],
            catalog);

        var result = await handler.Handle(new GetCurrentUserProfileQuery(admin.Id), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ActiveModules.Should().ContainInOrder("System", "Logging");
        result.Value.Permissions.Should().Equal("identity:user:view");
        result.Value.Menus.Should().ContainSingle(m => m.Code == "sys");
        result.Value.Menus[0].Children.Should().ContainSingle(m => m.Code == "sys:users");
        result.Value.Menus.Should().NotContain(m => m.Code == "crm");
    }
}
