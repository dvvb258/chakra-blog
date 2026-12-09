using System.Data;
using Npgsql;

namespace Chakra.BuildingBlocks.Data.Dapper;

/// <summary>
/// Default PostgreSQL implementation of <see cref="IDbConnectionFactory"/> sharing a single <see cref="NpgsqlDataSource"/> pool.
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
