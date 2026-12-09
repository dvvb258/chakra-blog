using System.Text.Json;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Data.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Chakra.BuildingBlocks.Data.Interceptors;

/// <summary>
/// Step 3 and Step 5 of the <c>SaveChangesAsync</c> pipeline (executed after <see cref="DomainEventInterceptor"/>):
/// serializes <see cref="Entity.IntegrationEvents"/> into <see cref="OutboxMessage"/> rows within the same transaction,
/// and wakes up the background outbox processor only after commit when no explicit ambient transaction remains open.
/// </summary>
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IntegrationEventRegistry _eventRegistry;
    private readonly OutboxWakeupChannel _wakeupChannel;
    private readonly TimeProvider _timeProvider;
    private bool _hasPendingOutboxMessages;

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
        _hasPendingOutboxMessages = false;
        base.SaveChangesFailed(eventData);
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _hasPendingOutboxMessages = false;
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

        foreach (var entity in entitiesWithIntegrationEvents)
        {
            foreach (var integrationEvent in entity.IntegrationEvents)
            {
                var eventType = integrationEvent.GetType();
                var eventName = _eventRegistry.GetEventName(eventType);
                var payload = JsonSerializer.Serialize(integrationEvent, eventType, SerializerOptions);
                outboxMessages.Add(OutboxMessage.Create(eventName, payload, occurredAt));
            }

            entity.ClearIntegrationEvents();
        }

        context.Set<OutboxMessage>().AddRange(outboxMessages);
        _hasPendingOutboxMessages = true;
    }

    private void SignalIfCommitted(DbContext? context)
    {
        if (!_hasPendingOutboxMessages)
        {
            return;
        }

        // Only signal immediately when EF Core owns an implicit transaction; explicit transactions rely on periodic polling or commit hooks.
        if (context?.Database.CurrentTransaction is null)
        {
            _hasPendingOutboxMessages = false;
            _wakeupChannel.TrySignal();
        }
    }
}
