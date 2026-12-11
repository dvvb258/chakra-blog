using System.Data.Common;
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
/// restores staged state on save failure or explicit transaction rollback, and wakes up the background outbox processor
/// per <see cref="DbContext"/> only after the enclosing transaction actually commits.
/// </summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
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
        HandleSavedChanges(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        HandleSavedChanges(eventData.Context);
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

    /// <inheritdoc />
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        CompleteExplicitTransaction(eventData.Context);
    }

    /// <inheritdoc />
    public Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        CompleteExplicitTransaction(eventData.Context);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
    {
        RollbackExplicitTransaction(eventData.Context);
    }

    /// <inheritdoc />
    public Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        RollbackExplicitTransaction(eventData.Context);
        return Task.CompletedTask;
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
        }

        context.Set<OutboxMessage>().AddRange(outboxMessages);

        var state = _pendingStates.GetOrCreateValue(context);
        state.HasPendingMessages = true;
        state.CurrentBatchSnapshots.AddRange(snapshots);
        state.CurrentBatchOutboxMessages.AddRange(outboxMessages);

        // Clear entity integration events only after all payloads serialize and stage cleanly.
        foreach (var entity in entitiesWithIntegrationEvents)
        {
            entity.ClearIntegrationEvents();
        }
    }

    private void HandleSavedChanges(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state))
        {
            return;
        }

        if (context.Database.CurrentTransaction is null)
        {
            state.CurrentBatchSnapshots.Clear();
            state.CurrentBatchOutboxMessages.Clear();
            state.TransactionSnapshots.Clear();
            state.TransactionOutboxMessages.Clear();

            if (state.HasPendingMessages)
            {
                state.HasPendingMessages = false;
                _wakeupChannel.TrySignal();
            }

            return;
        }

        // Preserve staged snapshots until the explicit transaction actually commits or rolls back.
        if (state.CurrentBatchSnapshots.Count > 0)
        {
            state.TransactionSnapshots.AddRange(state.CurrentBatchSnapshots);
            state.CurrentBatchSnapshots.Clear();
        }

        if (state.CurrentBatchOutboxMessages.Count > 0)
        {
            state.TransactionOutboxMessages.AddRange(state.CurrentBatchOutboxMessages);
            state.CurrentBatchOutboxMessages.Clear();
        }
    }

    private void CompleteExplicitTransaction(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state))
        {
            return;
        }

        state.CurrentBatchSnapshots.Clear();
        state.CurrentBatchOutboxMessages.Clear();
        state.TransactionSnapshots.Clear();
        state.TransactionOutboxMessages.Clear();

        if (state.HasPendingMessages)
        {
            state.HasPendingMessages = false;
            _wakeupChannel.TrySignal();
        }
    }

    internal void RollbackExplicitTransaction(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state))
        {
            return;
        }

        RestoreEntries(context, state.CurrentBatchOutboxMessages, state.CurrentBatchSnapshots);
        RestoreEntries(context, state.TransactionOutboxMessages, state.TransactionSnapshots);

        state.CurrentBatchSnapshots.Clear();
        state.CurrentBatchOutboxMessages.Clear();
        state.TransactionSnapshots.Clear();
        state.TransactionOutboxMessages.Clear();
        state.HasPendingMessages = false;
    }

    internal void RollbackStagedMessages(DbContext? context)
    {
        if (context is null || !_pendingStates.TryGetValue(context, out var state))
        {
            return;
        }

        RestoreEntries(context, state.CurrentBatchOutboxMessages, state.CurrentBatchSnapshots);

        state.CurrentBatchSnapshots.Clear();
        state.CurrentBatchOutboxMessages.Clear();

        if (context.Database.CurrentTransaction is null && state.TransactionSnapshots.Count == 0)
        {
            state.HasPendingMessages = false;
        }
    }

    private static void RestoreEntries(
        DbContext context,
        List<OutboxMessage> outboxMessages,
        List<(Entity Entity, IReadOnlyList<IIntegrationEvent> Events)> snapshots)
    {
        foreach (var message in outboxMessages)
        {
            var entry = context.Entry(message);
            if (entry.State != EntityState.Detached)
            {
                entry.State = EntityState.Detached;
            }
        }

        foreach (var (entity, events) in snapshots)
        {
            entity.RestoreIntegrationEvents(events);
        }
    }

    private sealed class OutboxPendingState
    {
        public bool HasPendingMessages { get; set; }

        public List<(Entity Entity, IReadOnlyList<IIntegrationEvent> Events)> CurrentBatchSnapshots { get; } = [];

        public List<OutboxMessage> CurrentBatchOutboxMessages { get; } = [];

        public List<(Entity Entity, IReadOnlyList<IIntegrationEvent> Events)> TransactionSnapshots { get; } = [];

        public List<OutboxMessage> TransactionOutboxMessages { get; } = [];
    }
}
