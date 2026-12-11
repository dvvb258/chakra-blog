namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Categorizes navigation menu tree items used by frontend routing and RBAC permissions.
/// </summary>
public enum MenuType
{
    /// <summary>
    /// Grouping directory node without a direct page component.
    /// </summary>
    Directory = 1,

    /// <summary>
    /// Routable frontend page node.
    /// </summary>
    Page = 2,

    /// <summary>
    /// Action/button-level permission node nested under a page.
    /// </summary>
    Button = 3,
}

/// <summary>
/// Declarative menu/permission seed item contributed by a module for idempotent upsert at startup.
/// </summary>
/// <param name="Code">Unique stable menu or button code.</param>
/// <param name="ParentCode">Optional parent menu code.</param>
/// <param name="Title">Display title.</param>
/// <param name="Type">Menu node type (directory, page, or button).</param>
/// <param name="Path">Optional frontend route path.</param>
/// <param name="Component">Optional frontend view component path.</param>
/// <param name="Icon">Optional icon identifier.</param>
/// <param name="PermissionCode">Optional associated permission code.</param>
/// <param name="SortOrder">Display sort order.</param>
public sealed record MenuSeedItem(
    string Code,
    string? ParentCode,
    string Title,
    MenuType Type = MenuType.Page,
    string? Path = null,
    string? Component = null,
    string? Icon = null,
    string? PermissionCode = null,
    int SortOrder = 0);
