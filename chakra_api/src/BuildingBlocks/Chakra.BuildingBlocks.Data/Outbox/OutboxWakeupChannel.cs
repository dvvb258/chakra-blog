using System.Threading.Channels;

namespace Chakra.BuildingBlocks.Data.Outbox;

/// <summary>
/// Coalescing signal channel used to wake up the background outbox processor immediately after commit.
/// </summary>
public sealed class OutboxWakeupChannel
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropWrite,
            SingleReader = true,
            SingleWriter = false,
        });

    /// <summary>
    /// Channel reader consumed by the background outbox processor.
    /// </summary>
    public ChannelReader<bool> Reader => _channel.Reader;

    /// <summary>
    /// Enqueues a non-blocking wakeup signal if none is already pending.
    /// </summary>
    public void TrySignal() => _channel.Writer.TryWrite(true);
}
