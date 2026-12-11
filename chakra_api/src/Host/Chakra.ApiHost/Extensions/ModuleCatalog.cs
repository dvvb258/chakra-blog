using System.Reflection;
using Chakra.ApiHost.Configuration;
using Chakra.BuildingBlocks.Core.Abstractions;

namespace Chakra.ApiHost.Extensions;

/// <summary>
/// Discovers, filters, and exposes active <see cref="IChakraModule"/> descriptors for the host composition root.
/// </summary>
public sealed class ModuleCatalog : IModuleCatalog
{
    private readonly HashSet<string> _enabledModuleNames;

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleCatalog"/> class from active ordered modules.
    /// </summary>
    /// <param name="activeModules">Active modules mounted in the host.</param>
    public ModuleCatalog(IEnumerable<IChakraModule> activeModules)
    {
        ArgumentNullException.ThrowIfNull(activeModules);

        Modules = activeModules
            .OrderBy(m => m.Order)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .Select(m => new ActiveModuleDescriptor(m.Name, m.Schema, m.Order, m.IsCore))
            .ToArray();

        _enabledModuleNames = Modules
            .Select(m => m.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public IReadOnlyList<ActiveModuleDescriptor> Modules { get; }

    /// <inheritdoc />
    public bool IsEnabled(string moduleName)
    {
        return !string.IsNullOrWhiteSpace(moduleName) && _enabledModuleNames.Contains(moduleName.Trim());
    }

    /// <summary>
    /// Discovers compiled <see cref="IChakraModule"/> implementations from <c>Chakra.Modules.*.dll</c>
    /// in <see cref="AppContext.BaseDirectory"/> and merges them with explicit fallback instances.
    /// </summary>
    /// <param name="explicitModules">Explicit module instances guaranteed to be included if present.</param>
    /// <returns>Deduplicated candidate modules.</returns>
    public static IChakraModule[] DiscoverCandidateModules(params IChakraModule[] explicitModules)
    {
        var byType = new Dictionary<Type, IChakraModule>();

        foreach (var module in explicitModules)
        {
            if (module is not null)
            {
                byType[module.GetType()] = module;
            }
        }

        var baseDir = AppContext.BaseDirectory;
        if (Directory.Exists(baseDir))
        {
            var loadedByName = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrWhiteSpace(a.GetName().Name))
                .GroupBy(a => a.GetName().Name!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var moduleFiles = Directory.GetFiles(baseDir, "Chakra.Modules.*.dll")
                .Where(path =>
                {
                    var name = Path.GetFileNameWithoutExtension(path);
                    return !name.EndsWith(".Contracts", StringComparison.OrdinalIgnoreCase);
                })
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase);

            foreach (var dllPath in moduleFiles)
            {
                var assemblyName = Path.GetFileNameWithoutExtension(dllPath);
                var assembly = loadedByName.TryGetValue(assemblyName, out var existing)
                    ? existing
                    : Assembly.LoadFrom(dllPath);

                var moduleTypes = assembly.GetTypes()
                    .Where(t => t is { IsClass: true, IsAbstract: false, IsPublic: true }
                        && typeof(IChakraModule).IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) is not null);

                foreach (var moduleType in moduleTypes)
                {
                    if (!byType.ContainsKey(moduleType))
                    {
                        byType[moduleType] = (IChakraModule)Activator.CreateInstance(moduleType)!;
                    }
                }
            }
        }

        return byType.Values
            .OrderBy(m => m.Order)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Filters candidate modules according to <c>Modules</c> configuration while preserving all core kernel modules.
    /// </summary>
    /// <param name="candidates">Candidate module instances.</param>
    /// <param name="configuration">Application configuration.</param>
    /// <returns>Ordered array of active modules to mount.</returns>
    public static IChakraModule[] SelectActiveModules(
        IEnumerable<IChakraModule> candidates,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(ModulesOptions.SectionName).Get<ModulesOptions>() ?? new ModulesOptions();
        var enabledEntries = (options.Enabled ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim())
            .ToArray();

        var allowAllMarker = enabledEntries.Any(e =>
            e == "*" || string.Equals(e, "All", StringComparison.OrdinalIgnoreCase));

        var restrictBusinessModules = !allowAllMarker
            && (options.RestrictBusinessModules || enabledEntries.Length > 0);

        var enabledSet = enabledEntries.ToHashSet(StringComparer.OrdinalIgnoreCase);

        return candidates
            .GroupBy(m => m.GetType())
            .Select(g => g.First())
            .Where(m => m.IsCore || !restrictBusinessModules || enabledSet.Contains(m.Name))
            .OrderBy(m => m.Order)
            .ThenBy(m => m.Name, StringComparer.Ordinal)
            .ToArray();
    }
}
