namespace Chakra.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Centralized cache key helpers for the Identity module.
/// </summary>
internal static class IdentityCacheKeys
{
    public static string UserAccess(long userId) => $"identity:user:access:{userId}";

    public static string UserPermissions(long userId) => $"identity:user:perms:{userId}";
}
