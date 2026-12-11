using System.Data;
using Chakra.BuildingBlocks.Data.Dapper;
using Npgsql;

namespace Chakra.BuildingBlocks.Data.Providers.PostgreSql;

/// <summary>
/// PostgreSQL implementation of <see cref="IDbConnectionFactory"/> sharing a single <see cref="NpgsqlDataSource"/> pool.
/// </summary>
public sealed class NpgsqlConnectionFactory : IDbConnectionFactory
{
    private readonly NpgsqlDataSource _dataSource;

    /// <summary>
    /// Initializes a new instance of the <see cref="NpgsqlConnectionFactory"/> class.
    /// </summary>
    /// <param name="dataSource">Shared PostgreSQL data source.</param>
    public NpgsqlConnectionFactory(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    /// <inheritdoc />
    public IDbConnection CreateConnection() => _dataSource.CreateConnection();
}
