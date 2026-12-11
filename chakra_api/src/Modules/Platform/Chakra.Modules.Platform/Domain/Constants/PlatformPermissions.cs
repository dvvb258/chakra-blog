namespace Chakra.Modules.Platform.Domain.Constants;

/// <summary>
/// Permission codes declared by the Platform module.
/// </summary>
public static class PlatformPermissions
{
    /// <summary>
    /// Allows reading administrative system configuration entries.
    /// </summary>
    public const string ConfigView = "platform:config:view";

    /// <summary>
    /// Allows creating, updating, and deleting system configuration entries.
    /// </summary>
    public const string ConfigManage = "platform:config:manage";
}
