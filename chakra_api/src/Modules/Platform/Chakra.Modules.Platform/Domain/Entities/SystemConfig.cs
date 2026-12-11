using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.Modules.Platform.Contracts;

namespace Chakra.Modules.Platform.Domain.Entities;

/// <summary>
/// Dynamic platform configuration entry stored in <c>platform.system_configs</c>.
/// </summary>
public sealed class SystemConfig : AuditableEntity, IAggregateRoot
{
    /// <summary>
    /// Unique configuration key (e.g., <c>site.title</c>).
    /// </summary>
    public string Key { get; private set; } = string.Empty;

    /// <summary>
    /// Configuration value payload.
    /// </summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>
    /// Logical configuration group (e.g., <c>general</c>, <c>security</c>).
    /// </summary>
    public string Group { get; private set; } = "general";

    /// <summary>
    /// Optional human-readable description.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Whether this entry may be exposed via public unauthenticated endpoints.
    /// </summary>
    public bool IsPublic { get; private set; }

    private SystemConfig()
    {
    }

    /// <summary>
    /// Creates a new configuration entry and enqueues <see cref="SystemConfigUpdatedIntegrationEvent"/>.
    /// </summary>
    /// <param name="key">Unique configuration key.</param>
    /// <param name="value">Configuration value.</param>
    /// <param name="group">Logical group name.</param>
    /// <param name="description">Optional description.</param>
    /// <param name="isPublic">Public visibility flag.</param>
    /// <returns>A newly initialized <see cref="SystemConfig"/>.</returns>
    public static SystemConfig Create(
        string key,
        string value,
        string group = "general",
        string? description = null,
        bool isPublic = false)
    {
        var normalizedKey = NormalizeKey(key);
        var normalizedGroup = NormalizeGroup(group);

        var config = new SystemConfig
        {
            Id = SnowflakeIdGenerator.NextId(),
            Key = normalizedKey,
            Value = value ?? string.Empty,
            Group = normalizedGroup,
            Description = description?.Trim(),
            IsPublic = isPublic,
        };

        config.AddIntegrationEvent(new SystemConfigUpdatedIntegrationEvent(
            config.Key,
            config.Group,
            config.IsPublic,
            SystemConfigChangeType.Created,
            config.Version,
            config.Value));

        return config;
    }

    /// <summary>
    /// Updates configuration fields and enqueues <see cref="SystemConfigUpdatedIntegrationEvent"/>.
    /// </summary>
    /// <param name="value">Updated value.</param>
    /// <param name="group">Updated logical group.</param>
    /// <param name="description">Updated description.</param>
    /// <param name="isPublic">Updated public visibility flag.</param>
    public void Update(string value, string group, string? description, bool isPublic)
    {
        Value = value ?? string.Empty;
        Group = NormalizeGroup(group);
        Description = description?.Trim();
        IsPublic = isPublic;

        AddIntegrationEvent(new SystemConfigUpdatedIntegrationEvent(
            Key,
            Group,
            IsPublic,
            SystemConfigChangeType.Updated,
            Version + 1,
            Value));
    }

    /// <summary>
    /// Marks the configuration entry as soft-deleted and emits an update integration event.
    /// </summary>
    public override void SoftDelete()
    {
        base.SoftDelete();
        AddIntegrationEvent(new SystemConfigUpdatedIntegrationEvent(
            Key,
            Group,
            IsPublic,
            SystemConfigChangeType.Deleted,
            Version + 1,
            null));
    }

    private static string NormalizeKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new DomainException("Configuration key must not be empty.", "PLATFORM.CONFIG_KEY_EMPTY");
        }

        return key.Trim();
    }

    private static string NormalizeGroup(string group)
    {
        return string.IsNullOrWhiteSpace(group) ? "general" : group.Trim();
    }
}
