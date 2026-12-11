using System.Runtime.CompilerServices;
using System.Text.Json;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Data.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Chakra.BuildingBlocks.Data.Interceptors;

/// <summary>
/// Step 3 and Step 5 of the <c>SaveChangesAsync</c> pipeline (executed after <see cref="DomainEventInterceptor"/>):
/// serializes <see cref="Entity.IntegrationEvents"/> into <see cref="OutboxMessage"/> rows within the same transaction,
/// restores staged state on failure, and wakes up the background outbox processor per <see cref="DbContext"/> after commit.
/// </summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IntegrationEventRegistry _eventRegistry;
    private readonly OutboxWakeupChannel _wakeupChannel;
    private readonly TimeProvider _timeProvider;
    private readonly ConditionalWeakTable<DbContext, OutboxPendingState> _pendingStates = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboxSaveChangesInterceptor"/> class.
    /// </summary>
    /// <param name="eventRegistry">Stable contract name registry for integration events.</param>
    /// <param name="wakeupChannel">Wakeup signal channel for the outbox processor.</param>
    /// <param name="timeProvider">UTC time provider.</param>
    public OutboxSaveChangesInterceptor(
        IntegrationEventRegistry eventRegistry,
        OutboxWakeupChannel wakeupChannel,
        TimeProvider timeProvider)
    {
        _eventRegistry = eventRegistry;
        _wakeupChannel = wakeupChannel;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            StageOutboxMessages(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            StageOutboxMessages(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        SignalIfCommitted(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        SignalIfCommitted(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        RollbackStagedMessages(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        RollbackStagedMessages(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void StageOutboxMessages(DbContext context)
    {
        var entitiesWithIntegrationEvents = context.ChangeTracker
            .Entries<Entity>()
            .Select(e => e.Entity)
            .Where(e => e.IntegrationEvents.Count > 0)
            .ToList();

        if (entitiesWithIntegrationEvents.Count == 0)
        {
            return;
        }

        var occurredAt = _timeProvider.GetUtcNow();
        var outboxMessages = new List<OutboxMessage>();
        var snapshots = new List<(Entity Entity, IReadOnlyList<IIntegrationEvent> Events)>(entitiesWithIntegrationEvents.Count);

        foreach (var entity in entitiesWithIntegrationEvents)
        {
            var captured = entity.IntegrationEvents.ToList();
            snapshots.Add((entity, captured));

            foreach (var integrationEvent in captured)
            {
                var eventType = integrationEvent.GetType();
                var eventName = _eventRegistry.GetEventName(eventType);
                var payload = JsonSerializer.Serialize(integrationEvent, eventType, SerializerOptions);
                outboxMessages.Add(OutboxMessage.Create(eventName, payload, occurredAt));
            }

            entity.ClearIntegrationEvents();
        }

        context.Set<OutboxMessage>().AddRange(outboxMessages);

        var state = _pendingStates.GetOrCreateValue(context);
        state.HasPendingMessages = true;
        state.CurrentBatchSnapshots.AddRange(snapshots);
        state.CurrentBatchOutboxMessages.AddRange(outboxMessages);
    }

    private void SignalIfCommitted(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state) || !state.HasPendingMessages)
        {
            return;
        }

        // Only signal immediately when EF Core owns an implicit transaction; clear staged rollback snapshots on save success.
        state.CurrentBatchSnapshots.Clear();
        state.CurrentBatchOutboxMessages.Clear();

        if (context.Database.CurrentTransaction is null)
        {
            state.HasPendingMessages = false;
            _wakeupChannel.TrySignal();
        }
    }

    internal void RollbackStagedMessages(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state))
        {
            return;
        }

        foreach (var message in state.CurrentBatchOutboxMessages)
        {
            var entry = context.Entry(message);
            if (entry.State == EntityState.Added)
            {
                entry.State = EntityState.Detached;
            }
        }

        foreach (var (entity, events) in state.CurrentBatchSnapshots)
        {
            entity.RestoreIntegrationEvents(events);
        }

        state.CurrentBatchSnapshots.Clear();
        state.CurrentBatchOutboxMessages.Clear();

        if (context.Database.CurrentTransaction is null)
        {
            state.HasPendingMessages = false;
        }
    }

    private sealed class OutboxPendingState
    {
        public bool HasPendingMessages { get; set; }

        public List<(Entity Entity, IReadOnlyList<IIntegrationEvent> Events)> CurrentBatchSnapshots { get; } = [];

        public List<OutboxMessage> CurrentBatchOutboxMessages { get; } = [];
    }
}
