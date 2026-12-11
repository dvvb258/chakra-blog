using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Domain;
using Chakra.BuildingBlocks.Core.Events;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Data.Persistence;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Chakra.Tests.Unit;

public class SaveChangesPipelineTests
{
    private sealed class FixedTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public void AdvanceBy(TimeSpan delta) => _utcNow = _utcNow.Add(delta);

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class StubCurrentUser : ICurrentUser
    {
        public long UserId { get; init; } = 9001L;

        public string Username { get; init; } = "tester";

        public bool IsAuthenticated { get; init; } = true;

        public bool IsInRole(string role) => false;
    }

    private sealed record OrderCreatedDomainEvent(long OrderId, bool TriggerInfiniteLoop = false) : IDomainEvent;

    private sealed record AuditTrailCreatedDomainEvent(string Note) : IDomainEvent;

    [EventName("test.order_created.v1")]
    private sealed record OrderCreatedIntegrationEvent(long OrderId) : IIntegrationEvent;

    [EventName("test.audit_created.v1")]
    private sealed record AuditCreatedIntegrationEvent(string Note) : IIntegrationEvent;

    private sealed class SampleOrder : AuditableEntity
    {
        public string Code { get; private set; } = string.Empty;

        private SampleOrder()
        {
        }

        public static SampleOrder Create(string code, bool triggerInfiniteLoop = false)
        {
            var order = new SampleOrder
            {
                Id = SnowflakeIdGenerator.NextId(),
                Code = code,
            };
            order.AddDomainEvent(new OrderCreatedDomainEvent(order.Id, triggerInfiniteLoop));
            order.AddIntegrationEvent(new OrderCreatedIntegrationEvent(order.Id));
            return order;
        }

        public static SampleOrder CreateWithZeroId(string code) => new() { Code = code };

        public void RecordIntegrationEvent(string note) => AddIntegrationEvent(new AuditCreatedIntegrationEvent(note));
    }

    private sealed class SampleFollowUp : AuditableEntity
    {
        public string Note { get; private set; } = string.Empty;

        private SampleFollowUp()
        {
        }

        public static SampleFollowUp Create(string note)
        {
            var followUp = new SampleFollowUp
            {
                Id = SnowflakeIdGenerator.NextId(),
                Note = note,
            };
            followUp.AddIntegrationEvent(new AuditCreatedIntegrationEvent(note));
            return followUp;
        }
    }

    private sealed class TestModuleDbContext : ModuleDbContext
    {
        public override string Schema => "test";

        public DbSet<SampleOrder> Orders => Set<SampleOrder>();

        public DbSet<SampleFollowUp> FollowUps => Set<SampleFollowUp>();

        public TestModuleDbContext(DbContextOptions<TestModuleDbContext> options)
            : base(options)
        {
        }
    }

    private sealed class OrderCreatedHandler : INotificationHandler<OrderCreatedDomainEvent>
    {
        private readonly TestModuleDbContext _dbContext;

        public OrderCreatedHandler(TestModuleDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public Task Handle(OrderCreatedDomainEvent notification, CancellationToken cancellationToken)
        {
            if (notification.TriggerInfiniteLoop)
            {
                var nextOrder = SampleOrder.Create("LOOP", triggerInfiniteLoop: true);
                _dbContext.Orders.Add(nextOrder);
                return Task.CompletedTask;
            }

            var followUp = SampleFollowUp.Create($"follow-up:{notification.OrderId}");
            followUp.SoftDelete(); // Verify newly added entities can still be audited cleanly
            _dbContext.FollowUps.Add(followUp);
            return Task.CompletedTask;
        }
    }

    private static (ServiceProvider Provider, FixedTimeProvider TimeProvider, OutboxWakeupChannel Channel) BuildContainer(string dbName)
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterType(typeof(OrderCreatedIntegrationEvent));
        registry.RegisterType(typeof(AuditCreatedIntegrationEvent));

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(fixedTime);
        services.AddSingleton<ICurrentUser>(new StubCurrentUser());
        services.AddSingleton(wakeupChannel);
        services.AddSingleton(registry);

        services.AddScoped<DomainEventInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<OutboxSaveChangesInterceptor>();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(SaveChangesPipelineTests).Assembly));

        services.AddDbContext<TestModuleDbContext>((sp, options) =>
        {
            options
                .UseInMemoryDatabase(dbName)
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventInterceptor>(),
                    sp.GetRequiredService<AuditableEntityInterceptor>(),
                    sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });

        return (services.BuildServiceProvider(), fixedTime, wakeupChannel);
    }

    [Fact]
    public void ParameterlessConstructor_ShouldLeaveIdZeroForOrmMaterialization()
    {
        var materialized = SampleOrder.CreateWithZeroId("ORM");

        materialized.Id.Should().Be(0);
    }

    [Fact]
    public async Task AuditableEntityInterceptor_WhenAddedWithZeroId_ShouldAssignSnowflakeIdAsFallback()
    {
        var (provider, _, _) = BuildContainer($"fallback-id-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TestModuleDbContext>();

            var order = SampleOrder.CreateWithZeroId("FALLBACK");
            order.Id.Should().Be(0);
            db.Orders.Add(order);

            await db.SaveChangesAsync();

            order.Id.Should().BeGreaterThan(0);
        }
    }

    [Fact]
    public async Task SaveChangesAsync_ShouldExecuteOrderedPipeline_AuditEntities_AndPersistOutboxMessages()
    {
        var (provider, timeProvider, channel) = BuildContainer($"pipeline-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TestModuleDbContext>();

            var order = SampleOrder.Create("ORD-001");
            db.Orders.Add(order);

            await db.SaveChangesAsync();

            // 1. Primary entity and cascading handler entity received Snowflake IDs and audit metadata.
            order.Id.Should().BeGreaterThan(0);
            order.CreatedAt.Should().Be(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
            order.CreatedBy.Should().Be(9001L);
            order.Version.Should().Be(1);
            order.DomainEvents.Should().BeEmpty();
            order.IntegrationEvents.Should().BeEmpty();

            var followUp = await db.FollowUps.IgnoreQueryFilters().SingleAsync();
            followUp.Id.Should().BeGreaterThan(0);
            followUp.CreatedBy.Should().Be(9001L);
            followUp.IsDeleted.Should().BeTrue();
            followUp.DeletedAt.Should().Be(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
            followUp.DeletedBy.Should().Be(9001L);

            // 2. Integration events from both primary entity and domain event handler persisted atomically.
            var outboxRows = await db.OutboxMessages.OrderBy(m => m.Id).ToListAsync();
            outboxRows.Should().HaveCount(2);
            outboxRows.Select(r => r.EventName).Should().BeEquivalentTo(
                ["test.order_created.v1", "test.audit_created.v1"]);
            outboxRows.Should().OnlyContain(r => r.Id > 0 && r.Status == OutboxStatus.Pending);

            // 3. Outbox wakeup channel was signaled post-commit.
            channel.Reader.TryRead(out var signaled).Should().BeTrue();
            signaled.Should().BeTrue();

            // 4. Subsequent soft-delete should set DeletedAt/DeletedBy and increment Version.
            timeProvider.AdvanceBy(TimeSpan.FromMinutes(5));
            order.SoftDelete();
            await db.SaveChangesAsync();

            order.Version.Should().Be(2);
            order.DeletedAt.Should().Be(new DateTimeOffset(2026, 12, 9, 8, 5, 0, TimeSpan.Zero));
            order.DeletedBy.Should().Be(9001L);

            var activeOrders = await db.Orders.ToListAsync();
            activeOrders.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task DomainEventInterceptor_WhenCascadingExceedsMaxDepth_ShouldThrow()
    {
        var (provider, _, _) = BuildContainer($"loop-{Guid.NewGuid()}");
        await using (provider)
        {
            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TestModuleDbContext>();

            db.Orders.Add(SampleOrder.Create("ORD-LOOP", triggerInfiniteLoop: true));

            var act = async () => await db.SaveChangesAsync();

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*exceeded maximum depth*");
        }
    }

    [Fact]
    public async Task OutboxSaveChangesInterceptor_WhenSaveFails_ShouldRestoreEventsAndDetachOutboxMessages()
    {
        var (provider, _, channel) = BuildContainer($"rollback-{Guid.NewGuid()}");
        await using (provider)
        {
            long orderId;
            using (var setupScope = provider.CreateScope())
            {
                var setupDb = setupScope.ServiceProvider.GetRequiredService<TestModuleDbContext>();
                var order = SampleOrder.Create("ORD-RETRY");
                setupDb.Orders.Add(order);
                await setupDb.SaveChangesAsync();
                orderId = order.Id;
                channel.Reader.TryRead(out _).Should().BeTrue();
            }

            using var scope = provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TestModuleDbContext>();
            var existing = await db.Orders.SingleAsync(o => o.Id == orderId);

            // Force a real EF Core concurrency failure after OutboxSaveChangesInterceptor stages the event.
            db.Entry(existing).Property(x => x.Version).OriginalValue = 999;
            existing.SoftDelete();
            existing.RecordIntegrationEvent("retry-safe");

            var failedAct = async () => await db.SaveChangesAsync();
            await failedAct.Should().ThrowAsync<ConcurrencyException>();

            // Staged integration events must be restored and temporary OutboxMessage entries detached without signaling.
            existing.IntegrationEvents.Should().ContainSingle();
            db.ChangeTracker.Entries<OutboxMessage>().Count(e => e.State == EntityState.Added).Should().Be(0);
            channel.Reader.TryRead(out _).Should().BeFalse();

            // Retry with the current Version -> succeeds and emits exactly one new OutboxMessage for the restored event.
            var countBeforeRetry = await db.OutboxMessages.CountAsync();
            db.Entry(existing).Property(x => x.Version).OriginalValue = 1;
            await db.SaveChangesAsync();

            existing.IntegrationEvents.Should().BeEmpty();
            var countAfterRetry = await db.OutboxMessages.CountAsync();
            countAfterRetry.Should().Be(countBeforeRetry + 1);
            channel.Reader.TryRead(out _).Should().BeTrue();
        }
    }

    [Fact]
    public async Task OutboxSaveChangesInterceptor_SharedAcrossMultipleDbContexts_ShouldIsolateStatePerContext()
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterType(typeof(AuditCreatedIntegrationEvent));

        var sharedInterceptor = new OutboxSaveChangesInterceptor(registry, wakeupChannel, fixedTime);

        var optionsA = new DbContextOptionsBuilder<TestModuleDbContext>()
            .UseInMemoryDatabase($"ctx-a-{Guid.NewGuid()}")
            .AddInterceptors(sharedInterceptor)
            .Options;
        var optionsB = new DbContextOptionsBuilder<TestModuleDbContext>()
            .UseInMemoryDatabase($"ctx-b-{Guid.NewGuid()}")
            .AddInterceptors(sharedInterceptor)
            .Options;

        await using var dbA = new TestModuleDbContext(optionsA);
        await using var dbB = new TestModuleDbContext(optionsB);

        // Seed an order in dbB so we can trigger a real SaveChangesAsync failure on dbB.
        var orderB = SampleOrder.Create("ORD-B");
        orderB.ClearEvents();
        dbB.Orders.Add(orderB);
        await dbB.SaveChangesAsync();
        wakeupChannel.Reader.TryRead(out _).Should().BeFalse();

        // Stage an event on Context A without completing SaveChanges yet.
        var entityA = SampleFollowUp.Create("from-A");
        dbA.FollowUps.Add(entityA);
        await sharedInterceptor.SavingChangesAsync(
            new Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData(null!, (_, _) => "saving", dbA),
            default);

        // Fail Context B's SaveChangesAsync; Context B's rollback must NOT wipe Context A's pending state.
        dbB.Entry(orderB).Property(x => x.Version).OriginalValue = 999;
        orderB.SoftDelete();
        var actB = async () => await dbB.SaveChangesAsync();
        await actB.Should().ThrowAsync<ConcurrencyException>();
        wakeupChannel.Reader.TryRead(out _).Should().BeFalse();

        // Now complete Context A's SavedChanges notification -> Context A must still signal wakeup.
        await sharedInterceptor.SavedChangesAsync(
            new Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesCompletedEventData(null!, (_, _) => "saved", dbA, 1),
            1);

        wakeupChannel.Reader.TryRead(out var signaled).Should().BeTrue();
        signaled.Should().BeTrue();
    }

    [Fact]
    public void OutboxSaveChangesInterceptor_ExplicitTransactionRollback_ShouldRestoreEventsWithoutSignaling()
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterType(typeof(AuditCreatedIntegrationEvent));

        var interceptor = new OutboxSaveChangesInterceptor(registry, wakeupChannel, fixedTime);
        var options = new DbContextOptionsBuilder<TestModuleDbContext>()
            .UseInMemoryDatabase($"tx-rollback-{Guid.NewGuid()}")
            .AddInterceptors(interceptor)
            .Options;

        using var db = new TestModuleDbContext(options);
        var entity = SampleFollowUp.Create("tx-event");
        db.FollowUps.Add(entity);

        interceptor.SavingChanges(
            new Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData(null!, (_, _) => "saving", db),
            default);

        entity.IntegrationEvents.Should().BeEmpty();
        db.ChangeTracker.Entries<OutboxMessage>().Count(e => e.State == EntityState.Added).Should().Be(1);

        interceptor.RollbackExplicitTransaction(db);

        entity.IntegrationEvents.Should().ContainSingle();
        db.ChangeTracker.Entries<OutboxMessage>().Count(e => e.State == EntityState.Added).Should().Be(0);
        wakeupChannel.Reader.TryRead(out _).Should().BeFalse();
    }

    [Fact]
    public void OutboxSaveChangesInterceptor_ExplicitTransactionRollbackAfterSave_ShouldDetachUnchangedOutboxMessages()
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 9, 8, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterType(typeof(AuditCreatedIntegrationEvent));

        var interceptor = new OutboxSaveChangesInterceptor(registry, wakeupChannel, fixedTime);
        var options = new DbContextOptionsBuilder<TestModuleDbContext>()
            .UseInMemoryDatabase($"tx-unchanged-{Guid.NewGuid()}")
            .AddInterceptors(interceptor)
            .Options;

        using var db = new TestModuleDbContext(options);
        var entity = SampleFollowUp.Create("tx-unchanged");
        db.FollowUps.Add(entity);

        interceptor.SavingChanges(
            new Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData(null!, (_, _) => "saving", db),
            default);

        var outboxEntry = db.ChangeTracker.Entries<OutboxMessage>().Should().ContainSingle().Subject;

        // Simulate EF Core marking the OutboxMessage Unchanged after an intermediate SaveChangesAsync inside an explicit transaction.
        outboxEntry.State = EntityState.Unchanged;

        interceptor.RollbackExplicitTransaction(db);

        outboxEntry.State.Should().Be(EntityState.Detached);
        entity.IntegrationEvents.Should().ContainSingle();
        wakeupChannel.Reader.TryRead(out _).Should().BeFalse();
    }
}
