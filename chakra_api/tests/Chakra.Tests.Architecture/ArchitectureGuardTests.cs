using System.Reflection;
using Chakra.ApiHost.Extensions;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.BuildingBlocks.Infrastructure.Caching;
using Chakra.BuildingBlocks.Web.Controllers;
using Chakra.BuildingBlocks.Web.Modularity;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NetArchTest.Rules;
using Xunit;

namespace Chakra.Tests.Architecture;

public class ArchitectureGuardTests
{
    private static readonly Assembly CoreAssembly = typeof(IChakraModule).Assembly;
    private static readonly Assembly DataAssembly = typeof(ModuleDbContext).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(MemoryCacheService).Assembly;
    private static readonly Assembly WebAssembly = typeof(BaseApiController).Assembly;
    private static readonly Assembly HostAssembly = typeof(ApiHost.Program).Assembly;

    private static readonly Assembly[] DiscoveredModuleAssemblies = DiscoverModuleAssemblies(contractsOnly: false);
    private static readonly Assembly[] DiscoveredContractAssemblies = DiscoverModuleAssemblies(contractsOnly: true);

    private static readonly Assembly[] AllSolutionAssemblies =
    [
        CoreAssembly,
        DataAssembly,
        InfrastructureAssembly,
        WebAssembly,
        HostAssembly,
        .. DiscoveredModuleAssemblies,
        .. DiscoveredContractAssemblies,
    ];

    [Fact]
    public void BuildingBlocksCore_ShouldNotDependOn_Web_EfCore_Data_Infrastructure_Or_Modules()
    {
        var result = Types.InAssembly(CoreAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Dapper",
                "StackExchange.Redis",
                "Chakra.BuildingBlocks.Data",
                "Chakra.BuildingBlocks.Infrastructure",
                "Chakra.BuildingBlocks.Web",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Core must stay pure C#. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void BuildingBlocksData_ShouldNotDependOn_Web_Infrastructure_Or_Modules()
    {
        var result = Types.InAssembly(DataAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Chakra.BuildingBlocks.Infrastructure",
                "Chakra.BuildingBlocks.Web",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Data must not depend on Web, Infrastructure, or Modules. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void BuildingBlocksInfrastructure_ShouldNotDependOn_Web_Data_EfCore_Or_Modules()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Dapper",
                "Chakra.BuildingBlocks.Data",
                "Chakra.BuildingBlocks.Web",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Infrastructure must not depend on Web, Data, EF Core, or Modules. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void BuildingBlocksWeb_ShouldNotDependOn_Data_Infrastructure_Or_Modules()
    {
        var result = Types.InAssembly(WebAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Dapper",
                "Chakra.BuildingBlocks.Data",
                "Chakra.BuildingBlocks.Infrastructure",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Web must not depend on Data, Infrastructure, or Modules. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void Controllers_ShouldNotBypassCqrs_ByDependingOnDataAccessOrEfCore()
    {
        var assemblies = new[] { WebAssembly, HostAssembly }.Concat(DiscoveredModuleAssemblies).ToArray();

        var result = Types.InAssemblies(assemblies)
            .That()
            .Inherit(typeof(ControllerBase))
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Dapper",
                "Npgsql",
                "Chakra.BuildingBlocks.Data")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"Controllers must dispatch via MediatR instead of touching EF Core or Dapper directly. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void ModuleDbContexts_ShouldInheritFrom_ModuleDbContext()
    {
        var assemblies = new[] { HostAssembly }.Concat(DiscoveredModuleAssemblies).ToArray();
        var dbContextTypes = assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t))
            .ToList();

        foreach (var dbContextType in dbContextTypes)
        {
            typeof(ModuleDbContext).IsAssignableFrom(dbContextType).Should().BeTrue(
                $"DbContext '{dbContextType.FullName}' must inherit from ModuleDbContext to enforce conventions and interceptors");
        }
    }

    [Fact]
    public void ModuleDomainLayer_ShouldNotDependOn_Infrastructure_EfCore_Npgsql_Or_Web()
    {
        if (DiscoveredModuleAssemblies.Length == 0)
        {
            return;
        }

        foreach (var moduleAssembly in DiscoveredModuleAssemblies)
        {
            var moduleName = moduleAssembly.GetName().Name!;
            var result = Types.InAssembly(moduleAssembly)
                .That()
                .ResideInNamespaceContaining(".Domain")
                .ShouldNot()
                .HaveDependencyOnAny(
                    "Microsoft.EntityFrameworkCore",
                    "Dapper",
                    "Npgsql",
                    "Microsoft.AspNetCore",
                    "Chakra.BuildingBlocks.Data",
                    "Chakra.BuildingBlocks.Web",
                    $"{moduleName}.Infrastructure")
                .GetResult();

            result.IsSuccessful.Should().BeTrue(
                $"Domain types in '{moduleName}' must stay pure C#. Violating types: {FormatTypes(result)}");
        }
    }

    [Fact]
    public void ModuleApplicationAndControllerLayers_ShouldNotDependOn_Npgsql_Or_AspNetCore()
    {
        if (DiscoveredModuleAssemblies.Length == 0)
        {
            return;
        }

        foreach (var moduleAssembly in DiscoveredModuleAssemblies)
        {
            var moduleName = moduleAssembly.GetName().Name!;

            // Application handlers use pragmatic single-file slices (ModuleDbContext or IDbConnectionFactory + Dapper),
            // so Application must stay free of AspNetCore, Controllers, and Npgsql driver types.
            var appResult = Types.InAssembly(moduleAssembly)
                .That()
                .ResideInNamespaceContaining(".Application")
                .ShouldNot()
                .HaveDependencyOnAny(
                    "Microsoft.AspNetCore",
                    "Npgsql",
                    $"{moduleName}.Controllers",
                    $"{moduleName}.Infrastructure.BackgroundJobs",
                    $"{moduleName}.Infrastructure.Seeding")
                .GetResult();

            appResult.IsSuccessful.Should().BeTrue(
                $"Application types in '{moduleName}' must not depend on AspNetCore, Controllers, or Npgsql. Violating types: {FormatTypes(appResult)}");

            var controllerResult = Types.InAssembly(moduleAssembly)
                .That()
                .ResideInNamespaceContaining(".Controllers")
                .ShouldNot()
                .HaveDependencyOnAny("Npgsql", "Dapper")
                .GetResult();

            controllerResult.IsSuccessful.Should().BeTrue(
                $"Controllers in '{moduleName}' must not depend on Npgsql or Dapper. Violating types: {FormatTypes(controllerResult)}");
        }
    }

    [Fact]
    public void ModuleImplementations_ShouldNotReference_OtherModuleImplementations()
    {
        foreach (var moduleAssembly in DiscoveredModuleAssemblies)
        {
            var selfName = moduleAssembly.GetName().Name!;
            var illegalRefs = moduleAssembly.GetReferencedAssemblies()
                .Select(a => a.Name!)
                .Where(name =>
                    name.StartsWith("Chakra.Modules.", StringComparison.Ordinal)
                    && !string.Equals(name, selfName, StringComparison.Ordinal)
                    && !name.EndsWith(".Contracts", StringComparison.Ordinal))
                .ToList();

            illegalRefs.Should().BeEmpty(
                $"module '{selfName}' must only reference other modules through *.Contracts, not directly ({string.Join(", ", illegalRefs)})");
        }
    }

    [Fact]
    public void ModuleContracts_ShouldRemainThinAndFreeOfOrmOrWebDependencies()
    {
        if (DiscoveredContractAssemblies.Length == 0)
        {
            return;
        }

        var result = Types.InAssemblies(DiscoveredContractAssemblies)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Dapper",
                "Npgsql",
                "Chakra.BuildingBlocks.Data",
                "Chakra.BuildingBlocks.Infrastructure",
                "Chakra.BuildingBlocks.Web")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"*.Contracts must not depend on ORM, Infrastructure, or Web layers. Violating types: {FormatTypes(result)}");

        foreach (var contractAssembly in DiscoveredContractAssemblies)
        {
            var forbiddenTypes = contractAssembly.GetTypes()
                .Where(t => typeof(Entity).IsAssignableFrom(t)
                            || typeof(DbContext).IsAssignableFrom(t)
                            || typeof(IChakraModule).IsAssignableFrom(t)
                            || (t.IsClass && !t.IsAbstract
                                && (t.Name.EndsWith("Service", StringComparison.Ordinal)
                                    || t.Name.EndsWith("Handler", StringComparison.Ordinal)
                                    || t.Name.EndsWith("Repository", StringComparison.Ordinal)
                                    || t.Name.EndsWith("Seeder", StringComparison.Ordinal))))
                .Select(t => t.FullName)
                .ToList();

            forbiddenTypes.Should().BeEmpty(
                $"*.Contracts '{contractAssembly.GetName().Name}' must only declare interfaces, DTOs, enums, and integration events");
        }
    }

    [Fact]
    public void IntegrationEvents_ShouldOnlyBeDefinedInContractsAssemblies()
    {
        var misplacedEvents = DiscoveredModuleAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IIntegrationEvent).IsAssignableFrom(t))
            .Select(t => t.FullName)
            .ToList();

        misplacedEvents.Should().BeEmpty(
            $"integration events must be placed in *.Contracts assemblies rather than module implementation assemblies ({string.Join(", ", misplacedEvents)})");
    }

    [Fact]
    public void AllSolutionModules_ShouldBeMountedInApiHost()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "ChakraCore.slnx")))
        {
            current = current.Parent;
        }

        if (current is null)
        {
            return;
        }

        var modulesRoot = Path.Combine(current.FullName, "src", "Modules");
        if (!Directory.Exists(modulesRoot))
        {
            return;
        }

        var expectedModuleNames = Directory.GetFiles(modulesRoot, "Chakra.Modules.*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(name => name is not null && !name.EndsWith(".Contracts", StringComparison.Ordinal))
            .Cast<string>()
            .ToArray();

        var loadedNames = DiscoveredModuleAssemblies.Select(a => a.GetName().Name!).ToHashSet(StringComparer.Ordinal);
        loadedNames.Should().Contain(
            expectedModuleNames,
            "every module implementation project in src/Modules must be referenced by Chakra.ApiHost so architecture guards inspect it");
    }

    [Fact]
    public void AllIntegrationEvents_ShouldDeclareEventNameAttribute()
    {
        var integrationEventTypes = AllSolutionAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IIntegrationEvent).IsAssignableFrom(t))
            .ToList();

        foreach (var eventType in integrationEventTypes)
        {
            eventType.GetCustomAttribute<EventNameAttribute>(inherit: false)
                .Should().NotBeNull($"integration event '{eventType.FullName}' must declare [EventName]");
        }
    }

    [Fact]
    public void AllControllerActions_ShouldRequireAuthorizationOrAllowAnonymous()
    {
        var controllerAssemblies = new[] { WebAssembly, HostAssembly }.Concat(DiscoveredModuleAssemblies);
        var controllerTypes = controllerAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();

        foreach (var controller in controllerTypes)
        {
            var hasClassAuth = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any()
                || controller.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any();

            if (hasClassAuth)
            {
                continue;
            }

            var publicActions = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && !m.IsDefined(typeof(NonActionAttribute), inherit: false));

            foreach (var action in publicActions)
            {
                var hasActionAuth = action.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any()
                    || action.GetCustomAttributes<AllowAnonymousAttribute>(inherit: true).Any();

                hasActionAuth.Should().BeTrue(
                    $"action '{controller.Name}.{action.Name}' must explicitly declare [RequirePermission], [Authorize], or [AllowAnonymous]");
            }
        }
    }

    [Fact]
    public void HostAuthorization_ShouldConfigureRequireAuthenticatedFallbackPolicy()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JwtSettings:Issuer"] = "ChakraCore",
                ["JwtSettings:Audience"] = "ChakraCore.Clients",
                ["JwtSettings:Secret"] = "ArchitectureTest-Valid-Secret-Key-At-Least-32-Chars",
            })
            .Build();

        services.AddHostAuthentication(configuration);
        using var provider = services.BuildServiceProvider();
        var authOptions = provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        authOptions.FallbackPolicy.Should().NotBeNull(
            "Host must enforce a fail-closed fallback authorization policy so unannotated endpoints require authentication");
        authOptions.FallbackPolicy!.Requirements.Should().Contain(r =>
            r.GetType().Name.Contains("DenyAnonymous", StringComparison.Ordinal));
    }

    [Fact]
    public void ModuleMinimalApiEndpoints_ShouldDeclareAuthorizationOrAllowAnonymousMetadata()
    {
        var webModuleTypes = DiscoveredModuleAssemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IWebChakraModule).IsAssignableFrom(t))
            .ToList();

        foreach (var moduleType in webModuleTypes)
        {
            var mapMethod = moduleType.GetMethod(nameof(IWebChakraModule.MapEndpoints));
            if (mapMethod is null || mapMethod.DeclaringType == typeof(IWebChakraModule))
            {
                continue;
            }

            var module = (IWebChakraModule)Activator.CreateInstance(moduleType)!;
            var builder = WebApplication.CreateSlimBuilder();
            var app = builder.Build();
            module.MapEndpoints(app);
            var dataSources = ((IEndpointRouteBuilder)app).DataSources;

            foreach (var endpoint in dataSources.SelectMany(ds => ds.Endpoints).OfType<RouteEndpoint>())
            {
                var hasMetadata = endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null
                    || endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;

                hasMetadata.Should().BeTrue(
                    $"minimal API endpoint '{endpoint.RoutePattern.RawText}' in module '{module.Name}' must declare authorization or AllowAnonymous metadata");
            }
        }
    }

    private static Assembly[] DiscoverModuleAssemblies(bool contractsOnly)
    {
        var baseDir = AppContext.BaseDirectory;
        if (!Directory.Exists(baseDir))
        {
            return [];
        }

        return Directory.GetFiles(baseDir, "Chakra.Modules.*.dll")
            .Where(path =>
            {
                var name = Path.GetFileNameWithoutExtension(path);
                var isContract = name.EndsWith(".Contracts", StringComparison.Ordinal);
                return contractsOnly ? isContract : !isContract;
            })
            .Select(Assembly.LoadFrom)
            .ToArray();
    }

    private static string FormatTypes(TestResult result)
    {
        return result.FailingTypeNames is { Count: > 0 }
            ? string.Join(", ", result.FailingTypeNames)
            : "none";
    }
}
