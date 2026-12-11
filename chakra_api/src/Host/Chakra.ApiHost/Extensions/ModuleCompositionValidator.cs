using System.Reflection;
using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Migrations;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Data.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Chakra.ApiHost.Extensions;

/// <summary>
/// Validates modular monolith composition invariants and multi-replica runtime prerequisites at host startup.
/// </summary>
internal static class ModuleCompositionValidator
{
    internal static void Validate(
        IReadOnlyList<IChakraModule> orderedModules,
        IServiceProvider rootServices,
        IConfiguration configuration)
    {
        if (orderedModules.Count == 0)
        {
            throw new InvalidOperationException("At least one IChakraModule must be registered in Program.cs.");
        }

        EnsureDistinct(orderedModules.Select(m => m.Name), "Name");
        EnsureDistinct(orderedModules.Select(m => m.Schema), "Schema");

        if (!string.Equals(orderedModules[0].Name, "System", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"System module must be registered with the lowest Order so system.outbox_messages is migrated first (found '{orderedModules[0].Name}').");
        }

        if (!orderedModules.Any(m => string.Equals(m.Name, "Logging", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Core Logging module must be registered in module composition.");
        }

        var registrations = rootServices.GetServices<ModuleDbContextRegistration>().ToList();
        using var scope = rootServices.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<IUserAccessValidator>();
        _ = scope.ServiceProvider.GetRequiredService<IPermissionChecker>();

        var seenPermissions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var provider in scope.ServiceProvider.GetServices<IPermissionDefinitionProvider>())
        {
            var providerName = provider.GetType().Name;
            foreach (var permission in provider.GetPermissions())
            {
                if (!seenPermissions.TryAdd(permission.Code, providerName))
                {
                    throw new InvalidOperationException(
                        $"Duplicate permission code '{permission.Code}' declared by '{providerName}' and '{seenPermissions[permission.Code]}'.");
                }
            }
        }

        var contexts = registrations
            .Select(r => (Registration: r, Context: (DbContext)scope.ServiceProvider.GetRequiredService(r.DbContextType)))
            .ToList();

        var outboxOwners = contexts.Where(c => c.Context is ModuleDbContext { IsOutboxTableOwner: true }).ToList();
        if (outboxOwners.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected exactly 1 ModuleDbContext owning the outbox table at startup, found {outboxOwners.Count}.");
        }

        var eventRegistry = rootServices.GetRequiredService<IntegrationEventRegistry>();
        var contractEvents = orderedModules
            .SelectMany(m => m.ContractAssemblies)
            .Distinct()
            .SelectMany(a => a.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IIntegrationEvent).IsAssignableFrom(t))
            .ToList();

        foreach (var eventType in contractEvents)
        {
            var eventAttr = eventType.GetCustomAttribute<EventNameAttribute>(inherit: false)
                ?? throw new InvalidOperationException(
                    $"Integration event '{eventType.FullName}' must declare [{nameof(EventNameAttribute)}].");

            if (eventRegistry.ResolveType(eventAttr.Name) != eventType)
            {
                throw new InvalidOperationException(
                    $"Integration event '{eventType.FullName}' ({eventAttr.Name}) is missing from IntegrationEventRegistry.");
            }
        }

        var multiReplica = configuration.GetValue<bool>("Deployment:MultiReplica");
        var redisEnabled = configuration.GetValue<bool>("Redis:Enabled");
        if (multiReplica)
        {
            if (!redisEnabled)
            {
                throw new InvalidOperationException(
                    "Deployment:MultiReplica=true requires Redis:Enabled=true so cache invalidation and distributed access checks remain consistent across replicas.");
            }

            if (string.IsNullOrWhiteSpace(configuration["Snowflake:WorkerId"]))
            {
                throw new InvalidOperationException(
                    "Deployment:MultiReplica=true requires an explicit unique Snowflake:WorkerId (0..31) configured per replica.");
            }
        }
    }

    private static void EnsureDistinct<T>(IEnumerable<T> values, string propertyName)
        where T : notnull
    {
        var seen = new HashSet<T>();
        foreach (var value in values)
        {
            if (!seen.Add(value))
            {
                throw new InvalidOperationException(
                    $"Duplicate module {propertyName} '{value}' detected in module composition.");
            }
        }
    }
}
