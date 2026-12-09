using System.Data;

namespace Chakra.BuildingBlocks.Data.Dapper;

/// <summary>
/// Database connection factory contract for Dapper read-side queries.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>
    /// Creates a new database connection instance backed by the shared <c>NpgsqlDataSource</c> pool.
    /// </summary>
    /// <returns>An unopened <see cref="IDbConnection"/> instance.</returns>
    IDbConnection CreateConnection();
}
