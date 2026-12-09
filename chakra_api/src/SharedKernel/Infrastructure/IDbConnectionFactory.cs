using System.Data;

namespace SharedKernel.Infrastructure;

/// <summary>
/// Database connection factory contract for Dapper read-side queries.
/// </summary>
public interface IDbConnectionFactory
{
    /// <summary>
    /// Creates a new database connection instance.
    /// </summary>
    /// <returns>An unopened <see cref="IDbConnection"/> instance.</returns>
    IDbConnection CreateConnection();
}
