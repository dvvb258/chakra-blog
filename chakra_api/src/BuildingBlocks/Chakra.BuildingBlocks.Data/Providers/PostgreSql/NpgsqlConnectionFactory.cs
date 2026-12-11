using System.Data;
using Chakra.BuildingBlocks.Data.Dapper;

namespace Chakra.BuildingBlocks.Data.Providers.PostgreSql;

/// <summary>
/// PostgreSQL implementation of <see cref="IDbConnectionFactory"/> backed by <see cref="NpgsqlDataSourceRegistry"/>.
/// </summary>
public sealed class NpgsqlConnectionFactory : IDbConnectionFactory
{
    private readonly NpgsqlDataSourceRegistry _registry;

    /// <summary>
    /// Initializes a new instance of the <see cref="NpgsqlConnectionFactory"/> class.
    /// </summary>
    /// <param name="registry">Shared PostgreSQL data source registry.</param>
    public NpgsqlConnectionFactory(NpgsqlDataSourceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _registry = registry;
    }

    /// <inheritdoc />
    public IDbConnection CreateConnection() => CreateConnection(NpgsqlDataSourceRegistry.DefaultConnectionName);

    /// <inheritdoc />
    public IDbConnection CreateConnection(string connectionName)
        => _registry.GetRequiredDataSource(connectionName).CreateConnection();
}
