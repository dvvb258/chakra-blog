using System.ComponentModel.DataAnnotations;

namespace Chakra.BuildingBlocks.Data.Outbox;

/// <summary>
/// Configuration options governing outbox leasing, retry limits, and retention cleanup.
/// Bound from the <c>Outbox</c> configuration section.
/// </summary>
public sealed class OutboxOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Outbox";

    /// <summary>Per-message processing lease duration in seconds.</summary>
    [Range(10, 3600)]
    public int LeaseSeconds { get; set; } = 300;

    /// <summary>Fallback polling interval in seconds when no wakeup signal arrives.</summary>
    [Range(1, 300)]
    public int PollIntervalSeconds { get; set; } = 5;

    /// <summary>Maximum delivery attempts before transitioning a message to DeadLetter.</summary>
    [Range(1, 100)]
    public int MaxRetries { get; set; } = 5;

    /// <summary>Retention period in days for processed outbox messages.</summary>
    [Range(1, 3650)]
    public int ProcessedRetentionDays { get; set; } = 30;

    /// <summary>Retention period in days for dead-letter outbox messages.</summary>
    [Range(1, 3650)]
    public int DeadLetterRetentionDays { get; set; } = 90;
}
