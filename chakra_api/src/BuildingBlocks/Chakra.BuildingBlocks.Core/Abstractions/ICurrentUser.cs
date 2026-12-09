namespace Chakra.BuildingBlocks.Core.Abstractions;

/// <summary>
/// Abstraction for accessing the currently authenticated user.
/// </summary>
public interface ICurrentUser
{
    /// <summary>
    /// Authenticated user ID (<c>0</c> when unauthenticated).
    /// </summary>
    long UserId { get; }

    /// <summary>
    /// Authenticated username.
    /// </summary>
    string Username { get; }

    /// <summary>
    /// Indicates whether the current request is authenticated.
    /// </summary>
    bool IsAuthenticated { get; }

    /// <summary>
    /// Checks whether the current user belongs to the specified role.
    /// </summary>
    /// <param name="role">Role code.</param>
    /// <returns><c>true</c> if the user has the role; otherwise <c>false</c>.</returns>
    bool IsInRole(string role);
}
