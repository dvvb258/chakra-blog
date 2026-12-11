namespace Chakra.Modules.Platform.Contracts;

/// <summary>
/// Read-only DTO representing a platform system configuration entry.
/// </summary>
/// <param name="Id">Snowflake identifier.</param>
/// <param name="Key">Unique configuration key.</param>
/// <param name="Value">Configuration value.</param>
/// <param name="Group">Logical configuration group.</param>
/// <param name="Description">Optional description.</param>
/// <param name="IsPublic">Whether the entry is exposed to unauthenticated clients.</param>
/// <param name="Version">Optimistic concurrency version.</param>
/// <param name="UpdatedAt">Last update timestamp in UTC.</param>
public sealed record SystemConfigDto(
    long Id,
    string Key,
    string Value,
    string Group,
    string? Description,
    bool IsPublic,
    int Version,
    DateTimeOffset UpdatedAt);
