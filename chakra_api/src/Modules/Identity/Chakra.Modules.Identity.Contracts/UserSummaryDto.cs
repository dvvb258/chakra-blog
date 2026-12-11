namespace Chakra.Modules.Identity.Contracts;

/// <summary>
/// Read-only user summary DTO exposed across module boundaries.
/// </summary>
/// <param name="Id">Snowflake user identifier.</param>
/// <param name="Username">Unique username.</param>
/// <param name="Nickname">Display nickname.</param>
/// <param name="Email">Optional email address.</param>
/// <param name="Avatar">Optional avatar path or URL.</param>
/// <param name="IsActive">Whether the user account is active.</param>
public sealed record UserSummaryDto(
    long Id,
    string Username,
    string Nickname,
    string? Email,
    string? Avatar,
    bool IsActive);
