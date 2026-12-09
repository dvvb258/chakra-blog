namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Declarative menu/permission seed item contributed by a module for idempotent upsert at startup.
/// </summary>
/// <param name="Code">Unique stable menu or button code.</param>
/// <param name="ParentCode">Optional parent menu code.</param>
/// <param name="Title">Display title.</param>
/// <param name="Path">Optional frontend route path.</param>
/// <param name="PermissionCode">Optional associated permission code.</param>
/// <param name="SortOrder">Display sort order.</param>
/// <param name="IsButton">Whether this item represents a button-level permission rather than a route.</param>
public sealed record MenuSeedItem(
    string Code,
    string? ParentCode,
    string Title,
    string? Path = null,
    string? PermissionCode = null,
    int SortOrder = 0,
    bool IsButton = false);
