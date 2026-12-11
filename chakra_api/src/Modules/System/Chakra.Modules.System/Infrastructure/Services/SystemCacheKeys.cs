namespace Chakra.Modules.System.Infrastructure.Services;

/// <summary>
/// Centralized cache key helpers for the System module.
/// </summary>
internal static class SystemCacheKeys
{
    public const string PublicConfigs = "platform:configs:public";

    public static string UserAccess(long userId) => $"identity:user:access:{userId}";

    public static string UserPermissions(long userId) => $"identity:user:perms:{userId}";

    public static string Config(string normalizedKey) => $"platform:config:{normalizedKey}";
}
