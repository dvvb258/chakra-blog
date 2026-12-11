using System.ComponentModel.DataAnnotations;

namespace Chakra.BuildingBlocks.Infrastructure.Caching;

/// <summary>
/// Configuration options controlling cache provider selection and defaults.
/// </summary>
public sealed class RedisOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Redis";

    /// <summary>
    /// Enables Redis distributed caching when <c>true</c>; otherwise uses in-process memory cache.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Key prefix prepended to all Redis cache entries.
    /// </summary>
    [Required]
    public string InstanceName { get; set; } = "chakracore:";

    /// <summary>
    /// Default cache expiration in minutes when callers omit an explicit duration.
    /// </summary>
    [Range(1, 10080)]
    public int DefaultExpirationMinutes { get; set; } = 15;

    /// <summary>
    /// Maximum local L1 memory cache duration in seconds when Redis L2 + backplane is enabled.
    /// </summary>
    [Range(1, 3600)]
    public int LocalCacheMaxSeconds { get; set; } = 60;
}
