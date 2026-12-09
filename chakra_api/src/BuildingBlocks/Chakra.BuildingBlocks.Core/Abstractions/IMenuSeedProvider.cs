namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Contract for modules to contribute default navigation menus and button permissions.
/// </summary>
public interface IMenuSeedProvider
{
    /// <summary>
    /// Returns menu seed items owned by the module.
    /// </summary>
    /// <returns>Read-only list of menu seed descriptors.</returns>
    IReadOnlyList<MenuSeedItem> GetMenuSeeds();
}
