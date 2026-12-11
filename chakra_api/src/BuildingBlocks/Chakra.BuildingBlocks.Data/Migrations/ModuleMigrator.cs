using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Data.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Chakra.BuildingBlocks.Data.Migrations;

/// <summary>
/// Coordinates multi-instance safe startup database migrations under a PostgreSQL advisory lock,
/// followed by idempotent <see cref="IDataSeeder"/> execution.
/// </summary>
public sealed class ModuleMigrator
{
    private const string MigrationLockKey = "chakracore:database:migrations";

    private readonly IServiceProvider _serviceProvider;
    private readonly IDistributedLock _distributedLock;
    private readonly IEnumerable<ModuleDbContextRegistration> _registrations;
    private readonly ILogger<ModuleMigrator> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleMigrator"/> class.
    /// </summary>
    /// <param name="serviceProvider">Root service provider used to create migration scopes.</param>
    /// <param name="distributedLock">Distributed lock implementation.</param>
    /// <param name="registrations">Registered module DbContext descriptors.</param>
    /// <param name="logger">Logger instance.</param>
    public ModuleMigrator(
        IServiceProvider serviceProvider,
        IDistributedLock distributedLock,
        IEnumerable<ModuleDbContextRegistration> registrations,
        ILogger<ModuleMigrator> logger)
    {
        _serviceProvider = serviceProvider;
        _distributedLock = distributedLock;
        _registrations = registrations;
        _logger = logger;
    }

    /// <summary>
    /// Acquires the cluster migration lock, applies pending EF Core migrations in module order,
    /// and executes registered <see cref="IDataSeeder"/> instances.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task MigrateAndSeedAsync(CancellationToken cancellationToken = default)
    {
        var orderedRegistrations = _registrations
            .OrderBy(r => r.Order)
            .ThenBy(r => r.Schema, StringComparer.Ordinal)
            .ToList();

        await using var lockHandle = await _distributedLock.AcquireAsync(
            MigrationLockKey,
            TimeSpan.FromMinutes(2),
            cancellationToken);

        await using var scope = _serviceProvider.CreateAsyncScope();

        var resolvedContexts = orderedRegistrations
            .Select(r => (Registration: r, Context: (DbContext)scope.ServiceProvider.GetRequiredService(r.DbContextType)))
            .ToList();

        if (resolvedContexts.Count > 0)
        {
            var outboxOwners = resolvedContexts
                .Where(x => x.Context is ModuleDbContext { IsOutboxTableOwner: true })
                .ToList();

            if (outboxOwners.Count != 1)
            {
                throw new InvalidOperationException(
                    $"Expected exactly 1 ModuleDbContext owning the outbox table, but found {outboxOwners.Count}.");
            }

            if (!ReferenceEquals(resolvedContexts[0].Context, outboxOwners[0].Context))
            {
                throw new InvalidOperationException(
                    $"Outbox-owning context '{outboxOwners[0].Registration.DbContextType.Name}' must have the lowest migration order so platform.outbox_messages exists before other modules migrate.");
            }
        }

        foreach (var (registration, dbContext) in resolvedContexts)
        {
            _logger.LogInformation(
                "Applying EF Core migrations for {DbContext} (schema: {Schema}, order: {Order}).",
                registration.DbContextType.Name,
                registration.Schema,
                registration.Order);

            await dbContext.Database.MigrateAsync(cancellationToken);
        }

        var seeders = scope.ServiceProvider
            .GetServices<IDataSeeder>()
            .OrderBy(s => s.Order)
            .ToList();

        foreach (var seeder in seeders)
        {
            _logger.LogInformation("Executing data seeder {Seeder}.", seeder.GetType().Name);
            await seeder.SeedAsync(cancellationToken);
        }
    }
}
