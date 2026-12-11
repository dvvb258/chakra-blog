namespace Chakra.Modules.Logging.Domain.Constants;

/// <summary>
/// Permission codes declared by the Logging module.
/// </summary>
public static class LoggingPermissions
{
    /// <summary>
    /// Allows querying audit and unhandled exception logs.
    /// </summary>
    public const string AuditLogView = "logging:audit:view";
}
