using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Exceptions;
using Chakra.BuildingBlocks.Data.Dapper;
using Chakra.BuildingBlocks.Data.Interceptors;
using Chakra.BuildingBlocks.Data.Outbox;
using Chakra.BuildingBlocks.Infrastructure.Caching;
using Chakra.Modules.Logging.Infrastructure.BackgroundJobs;
using Chakra.Modules.Logging.Infrastructure.Persistence;
using Chakra.Modules.Logging.Infrastructure.Services;
using Chakra.Modules.Platform.Application.Configs;
using Chakra.Modules.Platform.Contracts;
using Chakra.Modules.Platform.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Chakra.Tests.Unit;

public class PlatformAndLoggingTests
{
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubCurrentUser : ICurrentUser
    {
        public long UserId => 1001L;

        public string Username => "admin";

        public bool IsAuthenticated => true;

        public bool IsInRole(string role) => true;
    }

    [Fact]
    public async Task UpsertAndDeleteSystemConfig_ShouldPersistOutbox_EvictCache_AndEnforceConcurrency()
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));
        var wakeupChannel = new OutboxWakeupChannel();
        var registry = new IntegrationEventRegistry();
        registry.RegisterFromAssemblies([typeof(IConfigReader).Assembly]);

        using var memoryCache = new MemoryCache(new MemoryCacheOptions());
        var cacheService = new MemoryCacheService(memoryCache, Options.Create(new RedisOptions()));

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(fixedTime);
        services.AddSingleton<ICurrentUser>(new StubCurrentUser());
        services.AddSingleton<ICacheService>(cacheService);
        services.AddSingleton(wakeupChannel);
        services.AddSingleton(registry);

        services.AddScoped<DomainEventInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<OutboxSaveChangesInterceptor>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(PlatformAndLoggingTests).Assembly));

        var dbName = $"platform-test-{Guid.NewGuid()}";
        services.AddDbContext<PlatformDbContext>((sp, options) =>
        {
            options.UseInMemoryDatabase(dbName)
                .AddInterceptors(
                    sp.GetRequiredService<DomainEventInterceptor>(),
                    sp.GetRequiredService<AuditableEntityInterceptor>(),
                    sp.GetRequiredService<OutboxSaveChangesInterceptor>());
        });

        await using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        await cacheService.SetAsync("platform:config:site.title", "stale");
        await cacheService.SetAsync("platform:configs:public", new Dictionary<string, string> { ["site.title"] = "stale" });

        var upsertHandler = new UpsertSystemConfigHandler(db, cacheService);
        var created = await upsertHandler.Handle(
            new UpsertSystemConfigCommand("site.title", "Chakra", "general", "Title", true),
            CancellationToken.None);

        created.IsSuccess.Should().BeTrue();
        created.Value.Version.Should().Be(1);
        (await cacheService.GetAsync<string>("platform:config:site.title")).Should().BeNull();
        (await cacheService.GetAsync<Dictionary<string, string>>("platform:configs:public")).Should().BeNull();

        var outboxRows = await db.OutboxMessages.ToListAsync();
        outboxRows.Should().ContainSingle();
        outboxRows[0].EventName.Should().Be("platform.system_config_updated.v1");

        // Full-replacement PUT update updates Group and IsPublic explicitly and increments Version.
        using (var updateScope = provider.CreateScope())
        {
            var updateDb = updateScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var updateHandler = new UpsertSystemConfigHandler(updateDb, cacheService);
            var updated = await updateHandler.Handle(
                new UpsertSystemConfigCommand("site.title", "Chakra v2", "branding", "Updated desc", false),
                CancellationToken.None);

            updated.IsSuccess.Should().BeTrue();
            updated.Value.Group.Should().Be("branding");
            updated.Value.IsPublic.Should().BeFalse();
            updated.Value.Version.Should().Be(2);
        }

        // Stale expected version should trigger ConcurrencyException (isolated scope as in a real HTTP request)
        using (var staleScope = provider.CreateScope())
        {
            var staleDb = staleScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            var staleHandler = new UpsertSystemConfigHandler(staleDb, cacheService);
            var staleUpdate = async () => await staleHandler.Handle(
                new UpsertSystemConfigCommand("site.title", "Updated", "general", null, true, ExpectedVersion: 99),
                CancellationToken.None);
            await staleUpdate.Should().ThrowAsync<ConcurrencyException>();
        }

        using var deleteScope = provider.CreateScope();
        var deleteDb = deleteScope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var deleteHandler = new DeleteSystemConfigHandler(deleteDb, cacheService);
        var deleteResult = await deleteHandler.Handle(new DeleteSystemConfigCommand("site.title"), CancellationToken.None);
        deleteResult.IsSuccess.Should().BeTrue();

        var missingDelete = await deleteHandler.Handle(new DeleteSystemConfigCommand("site.title"), CancellationToken.None);
        missingDelete.IsFailure.Should().BeTrue();
        missingDelete.ErrorCode.Should().Be("PLATFORM.CONFIG_NOT_FOUND");
    }

    [Fact]
    public async Task ChannelAuditLogQueueAndWriter_ShouldBatchPersist_AndDropWhenFull()
    {
        var fixedTime = new FixedTimeProvider(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));
        var queue = new ChannelAuditLogQueue(fixedTime, NullLogger<ChannelAuditLogQueue>.Instance, capacity: 16);

        var services = new ServiceCollection();
        var dbName = $"logging-test-{Guid.NewGuid()}";
        services.AddDbContext<LoggingDbContext>(options => options.UseInMemoryDatabase(dbName));

        await using var provider = services.BuildServiceProvider();
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();

        for (var i = 0; i < 16; i++)
        {
            queue.TryEnqueue(new AuditLogEntry(
                ActionName: $"Cmd{i}",
                UserId: 1001L,
                Username: "admin",
                IsSuccess: true,
                ErrorCode: null,
                DurationMs: 12,
                OccurredAt: fixedTime.GetUtcNow(),
                TraceId: $"trace-{i}",
                Resource: "/api/test",
                IpAddress: "127.0.0.1")).Should().BeTrue();
        }

        // Queue capacity is 16 -> 17th item must drop non-blockingly.
        queue.TryEnqueue(new AuditLogEntry(
            ActionName: "OverflowCmd",
            UserId: null,
            Username: null,
            IsSuccess: false,
            ErrorCode: "ERR",
            DurationMs: 1,
            OccurredAt: fixedTime.GetUtcNow())).Should().BeFalse();

        var writer = new AuditLogWriterHostedService(queue, scopeFactory, fixedTime, NullLogger<AuditLogWriterHostedService>.Instance);
        await writer.StopAsync(CancellationToken.None);

        using var verifyScope = provider.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<LoggingDbContext>();
        var persisted = await db.AuditLogs.ToListAsync();
        persisted.Should().HaveCount(16);
        persisted.Select(x => x.Action).Should().NotContain("OverflowCmd");
        persisted.Should().OnlyContain(x => x.ErrorMessage == null);
    }

    [Fact]
    public void SqlLikeHelper_ShouldEscapeWildcards()
    {
        SqlLikeHelper.WrapContainsPattern(@" 100%_test\a ").Should().Be(@"%100\%\_test\\a%");
    }
}
