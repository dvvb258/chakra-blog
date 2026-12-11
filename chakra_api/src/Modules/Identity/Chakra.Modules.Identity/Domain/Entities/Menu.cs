using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Exceptions;

namespace Chakra.Modules.Identity.Domain.Entities;

/// <summary>
/// Dynamic navigation menu / button permission node stored in <c>identity.menus</c>.
/// </summary>
public sealed class Menu : AuditableEntity, IAggregateRoot
{
    /// <summary>Unique stable code used for idempotent startup seeding.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Optional parent menu ID.</summary>
    public long? ParentId { get; private set; }

    /// <summary>Display title.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Menu node category (Directory, Page, Button).</summary>
    public MenuType Type { get; private set; }

    /// <summary>Optional frontend route path.</summary>
    public string? Path { get; private set; }

    /// <summary>Optional frontend view component path.</summary>
    public string? Component { get; private set; }

    /// <summary>Optional icon name.</summary>
    public string? Icon { get; private set; }

    /// <summary>Optional RBAC permission code gating visibility/access.</summary>
    public string? PermissionCode { get; private set; }

    /// <summary>Display sort order.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Whether visible in navigation sidebar.</summary>
    public bool IsVisible { get; private set; } = true;

    private Menu()
    {
    }

    /// <summary>
    /// Creates a new menu node.
    /// </summary>
    /// <param name="code">Unique menu code.</param>
    /// <param name="parentId">Optional parent menu ID.</param>
    /// <param name="title">Display title.</param>
    /// <param name="type">Menu node type.</param>
    /// <param name="path">Optional route path.</param>
    /// <param name="component">Optional view component path.</param>
    /// <param name="icon">Optional icon identifier.</param>
    /// <param name="permissionCode">Optional permission code.</param>
    /// <param name="sortOrder">Sort order.</param>
    /// <param name="isVisible">Visibility flag.</param>
    /// <returns>Initialized <see cref="Menu"/>.</returns>
    public static Menu Create(
        string code,
        long? parentId,
        string title,
        MenuType type,
        string? path = null,
        string? component = null,
        string? icon = null,
        string? permissionCode = null,
        int sortOrder = 0,
        bool isVisible = true)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new DomainException("Menu code must not be empty.", "IDENTITY.MENU_CODE_EMPTY");
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("Menu title must not be empty.", "IDENTITY.MENU_TITLE_EMPTY");
        }

        return new Menu
        {
            Id = SnowflakeIdGenerator.NextId(),
            Code = code.Trim(),
            ParentId = parentId,
            Title = title.Trim(),
            Type = type,
            Path = NormalizeOptional(path),
            Component = NormalizeOptional(component),
            Icon = NormalizeOptional(icon),
            PermissionCode = NormalizeOptional(permissionCode),
            SortOrder = sortOrder,
            IsVisible = isVisible,
        };
    }

    /// <summary>
    /// Updates menu properties via administrative edit.
    /// </summary>
    /// <param name="parentId">Parent menu ID.</param>
    /// <param name="title">Display title.</param>
    /// <param name="type">Menu type.</param>
    /// <param name="path">Route path.</param>
    /// <param name="component">Component path.</param>
    /// <param name="icon">Icon identifier.</param>
    /// <param name="permissionCode">Permission code.</param>
    /// <param name="sortOrder">Sort order.</param>
    /// <param name="isVisible">Visibility flag.</param>
    public void Update(
        long? parentId,
        string title,
        MenuType type,
        string? path,
        string? component,
        string? icon,
        string? permissionCode,
        int sortOrder,
        bool isVisible)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new DomainException("Menu title must not be empty.", "IDENTITY.MENU_TITLE_EMPTY");
        }

        ParentId = parentId;
        Title = title.Trim();
        Type = type;
        Path = NormalizeOptional(path);
        Component = NormalizeOptional(component);
        Icon = NormalizeOptional(icon);
        PermissionCode = NormalizeOptional(permissionCode);
        SortOrder = sortOrder;
        IsVisible = isVisible;
    }

    /// <summary>
    /// Synchronizes structural metadata from module seed definitions without overwriting
    /// administrator-customized <see cref="Title"/> or <see cref="SortOrder"/>.
    /// </summary>
    /// <param name="parentId">Resolved parent menu ID.</param>
    /// <param name="type">Menu node type.</param>
    /// <param name="path">Route path.</param>
    /// <param name="component">Component path.</param>
    /// <param name="icon">Icon identifier.</param>
    /// <param name="permissionCode">Permission code.</param>
    public void SyncStructureFromSeed(
        long? parentId,
        MenuType type,
        string? path,
        string? component,
        string? icon,
        string? permissionCode)
    {
        ParentId = parentId;
        Type = type;
        Path = NormalizeOptional(path);
        Component = NormalizeOptional(component);
        Icon = NormalizeOptional(icon);
        PermissionCode = NormalizeOptional(permissionCode);
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
