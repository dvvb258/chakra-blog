using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.BuildingBlocks.Web.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NetArchTest.Rules;
using Xunit;

namespace Chakra.Tests.Architecture;

public class ArchitectureGuardTests
{
    private static readonly Assembly CoreAssembly = typeof(IChakraModule).Assembly;
    private static readonly Assembly DataAssembly = typeof(ModuleDbContext).Assembly;
    private static readonly Assembly WebAssembly = typeof(BaseApiController).Assembly;
    private static readonly Assembly HostAssembly = typeof(ApiHost.Program).Assembly;

    private static readonly Assembly[] DiscoveredModuleAssemblies = DiscoverModuleAssemblies(contractsOnly: false);
    private static readonly Assembly[] DiscoveredContractAssemblies = DiscoverModuleAssemblies(contractsOnly: true);

    private static readonly Assembly[] AllSolutionAssemblies =
    [
        CoreAssembly,
        DataAssembly,
        WebAssembly,
        HostAssembly,
        .. DiscoveredModuleAssemblies,
        .. DiscoveredContractAssemblies,
    ];

    [Fact]
    public void BuildingBlocksCore_ShouldNotDependOn_Web_EfCore_Data_Or_Modules()
    {
        var result = Types.InAssembly(CoreAssembly)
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
            $"BuildingBlocks.Core must stay pure C#. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void BuildingBlocksData_ShouldNotDependOn_Web_Or_Modules()
    {
        var result = Types.InAssembly(DataAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.AspNetCore",
                "Chakra.BuildingBlocks.Web",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Data must not depend on Web or Modules. Violating types: {FormatTypes(result)}");
    }

    [Fact]
    public void BuildingBlocksWeb_ShouldNotDependOn_Data_Or_Modules()
    {
        var result = Types.InAssembly(WebAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Dapper",
                "Chakra.BuildingBlocks.Data",
                "Chakra.Modules")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"BuildingBlocks.Web must not depend on Data or Modules. Violating types: {FormatTypes(result)}");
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
    public void ModuleDomainLayer_ShouldNotDependOn_Infrastructure_EfCore_Or_Web()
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
                "Chakra.BuildingBlocks.Web")
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            $"*.Contracts must not depend on ORM or Web layers. Violating types: {FormatTypes(result)}");

        foreach (var contractAssembly in DiscoveredContractAssemblies)
        {
            var forbiddenTypes = contractAssembly.GetTypes()
                .Where(t => typeof(Entity).IsAssignableFrom(t)
                            || typeof(DbContext).IsAssignableFrom(t)
                            || typeof(IChakraModule).IsAssignableFrom(t))
                .Select(t => t.FullName)
                .ToList();

            forbiddenTypes.Should().BeEmpty(
                $"*.Contracts '{contractAssembly.GetName().Name}' must only declare interfaces, DTOs, enums, and integration events");
        }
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
