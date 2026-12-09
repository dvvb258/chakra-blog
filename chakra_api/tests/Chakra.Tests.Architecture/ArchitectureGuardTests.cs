using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Persistence;
using Chakra.BuildingBlocks.Web.Controllers;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;
using Xunit;

namespace Chakra.Tests.Architecture;

public class ArchitectureGuardTests
{
    private static readonly Assembly CoreAssembly = typeof(IChakraModule).Assembly;
    private static readonly Assembly DataAssembly = typeof(ModuleDbContext).Assembly;
    private static readonly Assembly WebAssembly = typeof(BaseApiController).Assembly;
    private static readonly Assembly HostAssembly = typeof(ApiHost.Program).Assembly;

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
    public void AllIntegrationEvents_ShouldDeclareEventNameAttribute()
    {
        var assemblies = new[] { CoreAssembly, DataAssembly, WebAssembly, HostAssembly };
        var integrationEventTypes = assemblies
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
        var assemblies = new[] { WebAssembly, HostAssembly };
        var controllerTypes = assemblies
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

    private static string FormatTypes(TestResult result)
    {
        return result.FailingTypeNames is { Count: > 0 }
            ? string.Join(", ", result.FailingTypeNames)
            : "none";
    }
}
