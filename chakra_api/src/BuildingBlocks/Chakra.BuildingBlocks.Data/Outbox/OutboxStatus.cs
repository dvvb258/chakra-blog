namespace Chakra.BuildingBlocks.Data.Outbox;

/// <summary>
/// Processing lifecycle status of a transactional outbox message.
/// </summary>
public enum OutboxStatus
{
    /// <summary>
    /// Waiting to be claimed by an outbox processor worker.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Temporarily leased by a processor worker under <c>locked_until</c>.
    /// </summary>
    Processing = 1,

    /// <summary>
    /// Successfully dispatched to all in-process handlers.
    /// </summary>
    Processed = 2,

    /// <summary>
    /// Exhausted retry attempts and moved to dead-letter state for operator inspection.
    /// </summary>
    DeadLetter = 3,
}
