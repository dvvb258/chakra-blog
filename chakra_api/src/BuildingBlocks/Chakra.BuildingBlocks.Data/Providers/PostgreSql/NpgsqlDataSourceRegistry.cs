using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Chakra.BuildingBlocks.Data.Providers.PostgreSql;

/// <summary>
/// Manages shared PostgreSQL <see cref="NpgsqlDataSource"/> connection pools by connection string name.
/// Optional named connections (such as <c>LoggingConnection</c>) automatically reuse the primary
/// <c>DefaultConnection</c> pool when omitted, blank, or identical to <c>DefaultConnection</c>.
/// </summary>
public sealed class NpgsqlDataSourceRegistry : IDisposable, IAsyncDisposable
{
    /// <summary>
    /// Default primary connection string name.
    /// </summary>
    public const string DefaultConnectionName = "DefaultConnection";

    private readonly IConfiguration _configuration;
    private readonly string? _defaultConnectionString;
    private readonly NpgsqlDataSource? _defaultDataSource;
    private readonly ConcurrentDictionary<string, NpgsqlDataSource> _namedDataSources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _createLock = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="NpgsqlDataSourceRegistry"/> class.
    /// </summary>
    /// <param name="configuration">Application configuration.</param>
    public NpgsqlDataSourceRegistry(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _configuration = configuration;

        var defaultConn = configuration.GetConnectionString(DefaultConnectionName);
        if (!string.IsNullOrWhiteSpace(defaultConn))
        {
            _defaultConnectionString = defaultConn.Trim();
            _defaultDataSource = new NpgsqlDataSourceBuilder(_defaultConnectionString).Build();
        }
    }

    /// <summary>
    /// Primary <c>DefaultConnection</c> data source, or <c>null</c> if unconfigured.
    /// </summary>
    public NpgsqlDataSource? DefaultDataSource => _defaultDataSource;

    /// <summary>
    /// Resolves the <see cref="NpgsqlDataSource"/> for <paramref name="connectionName"/>,
    /// falling back to <see cref="DefaultDataSource"/> when omitted, blank, or identical to <c>DefaultConnection</c>.
    /// </summary>
    /// <param name="connectionName">Optional connection string name.</param>
    /// <returns>The resolved <see cref="NpgsqlDataSource"/>.</returns>
    public NpgsqlDataSource GetRequiredDataSource(string? connectionName = DefaultConnectionName)
    {
        var resolved = GetDataSourceOrNull(connectionName);
        if (resolved is null)
        {
            var effectiveName = string.IsNullOrWhiteSpace(connectionName) ? DefaultConnectionName : connectionName.Trim();
            throw new InvalidOperationException(
                $"ConnectionStrings:{effectiveName} (or fallback ConnectionStrings:{DefaultConnectionName}) must be configured.");
        }

        return resolved;
    }

    /// <summary>
    /// Resolves the <see cref="NpgsqlDataSource"/> for <paramref name="connectionName"/>,
    /// or returns <c>null</c> if neither it nor <c>DefaultConnection</c> is configured.
    /// </summary>
    /// <param name="connectionName">Optional connection string name.</param>
    /// <returns>The resolved <see cref="NpgsqlDataSource"/> or <c>null</c>.</returns>
    public NpgsqlDataSource? GetDataSourceOrNull(string? connectionName = DefaultConnectionName)
    {
        var normalizedName = string.IsNullOrWhiteSpace(connectionName)
            ? DefaultConnectionName
            : connectionName.Trim();

        if (string.Equals(normalizedName, DefaultConnectionName, StringComparison.OrdinalIgnoreCase))
        {
            return _defaultDataSource;
        }

        var candidateConn = _configuration.GetConnectionString(normalizedName)?.Trim();
        if (string.IsNullOrWhiteSpace(candidateConn)
            || string.Equals(candidateConn, _defaultConnectionString, StringComparison.Ordinal))
        {
            return _defaultDataSource;
        }

        if (_namedDataSources.TryGetValue(normalizedName, out var existing))
        {
            return existing;
        }

        lock (_createLock)
        {
            if (_namedDataSources.TryGetValue(normalizedName, out existing))
            {
                return existing;
            }

            var created = new NpgsqlDataSourceBuilder(candidateConn).Build();
            _namedDataSources[normalizedName] = created;
            return created;
        }
    }

    /// <summary>
    /// Returns all distinct non-default connection names and their dedicated <see cref="NpgsqlDataSource"/> pools.
    /// </summary>
    /// <returns>Collection of distinct named data sources.</returns>
    public IReadOnlyList<(string ConnectionName, NpgsqlDataSource DataSource)> GetDistinctNamedDataSources()
    {
        return _namedDataSources
            .Select(kvp => (kvp.Key, kvp.Value))
            .OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _defaultDataSource?.Dispose();
        foreach (var dataSource in _namedDataSources.Values)
        {
            dataSource.Dispose();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_defaultDataSource is not null)
        {
            await _defaultDataSource.DisposeAsync();
        }

        foreach (var dataSource in _namedDataSources.Values)
        {
            await dataSource.DisposeAsync();
        }
    }
}
