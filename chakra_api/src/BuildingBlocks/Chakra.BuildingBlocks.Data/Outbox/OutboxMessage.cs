using Chakra.BuildingBlocks.Core.Domain;

namespace Chakra.BuildingBlocks.Data.Outbox;

/// <summary>
/// Persisted transactional outbox message stored in <c>platform.outbox_messages</c>.
/// </summary>
public sealed class OutboxMessage : Entity
{
    /// <summary>
    /// Stable event contract name declared via <see cref="Core.Events.EventNameAttribute"/>.
    /// </summary>
    public string EventName { get; private set; } = string.Empty;

    /// <summary>
    /// JSON-serialized integration event payload (<c>jsonb</c>).
    /// </summary>
    public string Payload { get; private set; } = string.Empty;

    /// <summary>
    /// UTC timestamp when the integration event occurred.
    /// </summary>
    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>
    /// Current outbox processing status.
    /// </summary>
    public OutboxStatus Status { get; private set; }

    /// <summary>
    /// Lease expiration timestamp in UTC while in <see cref="OutboxStatus.Processing"/>.
    /// </summary>
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>
    /// Fenced worker lease token preventing stale workers from overwriting newer claims after lease expiration.
    /// </summary>
    public Guid? LeaseToken { get; private set; }

    /// <summary>
    /// UTC timestamp when the message was successfully processed.
    /// </summary>
    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <summary>
    /// Number of failed delivery attempts so far.
    /// </summary>
    public int RetryCount { get; private set; }

    /// <summary>
    /// Earliest UTC timestamp for the next delivery attempt.
    /// </summary>
    public DateTimeOffset NextRetryAt { get; private set; }

    /// <summary>
    /// Last delivery failure summary, if any.
    /// </summary>
    public string? LastError { get; private set; }

    private OutboxMessage()
    {
    }

    /// <summary>
    /// Creates a new pending outbox message with an explicit Snowflake ID and UTC timestamp.
    /// Outbox messages are added after the audit interceptor runs, so they assign their own ID directly.
    /// </summary>
    /// <param name="eventName">Stable contract event name.</param>
    /// <param name="payload">JSON-serialized payload.</param>
    /// <param name="occurredAt">UTC occurrence timestamp.</param>
    /// <returns>A newly initialized <see cref="OutboxMessage"/>.</returns>
    public static OutboxMessage Create(string eventName, string payload, DateTimeOffset occurredAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentException.ThrowIfNullOrWhiteSpace(payload);

        return new OutboxMessage
        {
            Id = SnowflakeIdGenerator.NextId(),
            EventName = eventName,
            Payload = payload,
            OccurredAt = occurredAt,
            Status = OutboxStatus.Pending,
            NextRetryAt = occurredAt,
            RetryCount = 0,
        };
    }
}
