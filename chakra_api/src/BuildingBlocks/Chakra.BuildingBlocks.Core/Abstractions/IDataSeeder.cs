namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Idempotent startup data seeder executed after database migrations complete.
/// </summary>
public interface IDataSeeder
{
    /// <summary>
    /// Execution order (lower runs first).
    /// </summary>
    int Order => 100;

    /// <summary>
    /// Executes idempotent seed operations.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SeedAsync(CancellationToken cancellationToken = default);
}
