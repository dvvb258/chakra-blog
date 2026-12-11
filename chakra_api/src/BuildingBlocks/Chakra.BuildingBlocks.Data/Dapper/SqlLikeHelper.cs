namespace Chakra.BuildingBlocks.Data.Dapper;

/// <summary>
/// Helpers for escaping wildcard characters in PostgreSQL <c>ILIKE</c> / <c>LIKE</c> parameters.
/// </summary>
public static class SqlLikeHelper
{
    /// <summary>
    /// Escapes backslash, percent, and underscore characters so user input is matched literally within a <c>%</c>-wrapped pattern.
    /// </summary>
    /// <param name="input">Raw search keyword.</param>
    /// <returns>Escaped substring wrapped in <c>%</c> wildcards using <c>\</c> as the escape character.</returns>
    public static string WrapContainsPattern(string input)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var escaped = input.Trim()
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

        return $"%{escaped}%";
    }
}
