using System.Threading.Channels;
using Chakra.BuildingBlocks.Core.Abstractions;
using Microsoft.Extensions.Logging;

namespace Chakra.Modules.Logging.Infrastructure.Services;

/// <summary>
/// Non-blocking bounded <see cref="Channel{T}"/> implementation of <see cref="IAuditLogQueue"/>.
/// Drops excess entries when full and emits throttled warnings so business requests are never blocked.
/// </summary>
public sealed class ChannelAuditLogQueue : IAuditLogQueue
{
    private const int DefaultCapacity = 4096;

    private readonly Channel<AuditLogEntry> _channel;
    private readonly int _capacity;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ChannelAuditLogQueue> _logger;
    private long _lastDropWarningTicks;

    /// <summary>
    /// Channel reader consumed by the background writer service.
    /// </summary>
    public ChannelReader<AuditLogEntry> Reader => _channel.Reader;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelAuditLogQueue"/> class.
    /// </summary>
    /// <param name="timeProvider">UTC time provider.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="capacity">Optional queue capacity (defaults to 4096).</param>
    public ChannelAuditLogQueue(
        TimeProvider timeProvider,
        ILogger<ChannelAuditLogQueue> logger,
        int capacity = DefaultCapacity)
    {
        _capacity = Math.Max(16, capacity);
        _timeProvider = timeProvider;
        _logger = logger;
        _channel = Channel.CreateBounded<AuditLogEntry>(
            new BoundedChannelOptions(_capacity)
            {
                // Use Wait so TryWrite remains non-blocking and returns false when full, allowing throttled drop warnings.
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false,
            });
    }

    /// <inheritdoc />
    public bool TryEnqueue(AuditLogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (_channel.Writer.TryWrite(entry))
        {
            return true;
        }

        LogThrottledDropWarning(entry.ActionName);
        return false;
    }

    /// <summary>
    /// Marks the channel writer as completed so the consumer can drain remaining entries during shutdown.
    /// </summary>
    public void Complete() => _channel.Writer.TryComplete();

    private void LogThrottledDropWarning(string actionName)
    {
        var nowTicks = _timeProvider.GetUtcNow().UtcTicks;
        var previousTicks = Interlocked.Read(ref _lastDropWarningTicks);

        // Emit at most one drop warning per 10 seconds to prevent log storms under heavy load.
        if (nowTicks - previousTicks >= TimeSpan.TicksPerSecond * 10
            && Interlocked.CompareExchange(ref _lastDropWarningTicks, nowTicks, previousTicks) == previousTicks)
        {
            _logger.LogWarning(
                "Audit log channel is full (capacity {Capacity}); dropping audit entry for '{ActionName}'.",
                _capacity,
                actionName);
        }
    }
}
