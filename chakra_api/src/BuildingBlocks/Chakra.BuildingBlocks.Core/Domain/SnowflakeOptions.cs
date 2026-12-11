using System.ComponentModel.DataAnnotations;

namespace Chakra.BuildingBlocks.Core.Domain;

/// <summary>
/// Strongly typed configuration options for Snowflake ID generation.
/// </summary>
public sealed class SnowflakeOptions
{
    /// <summary>
    /// Configuration section name.
    /// </summary>
    public const string SectionName = "Snowflake";

    /// <summary>
    /// Unique worker identifier for the current application instance (0..31).
    /// </summary>
    [Range(0, 31, ErrorMessage = "Snowflake:WorkerId must be between 0 and 31.")]
    public ushort WorkerId { get; set; } = 1;
}
