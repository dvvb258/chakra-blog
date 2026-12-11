namespace Chakra.Modules.Platform.Contracts;

/// <summary>
/// Read-only cross-module service for reading platform configuration parameters.
/// </summary>
public interface IConfigReader
{
    /// <summary>
    /// Reads the raw string value for the specified configuration key, or <c>null</c> if absent.
    /// </summary>
    /// <param name="key">Configuration key.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Configuration value if found; otherwise <c>null</c>.</returns>
    Task<string?> GetValueAsync(string key, CancellationToken cancellationToken = default);
}
