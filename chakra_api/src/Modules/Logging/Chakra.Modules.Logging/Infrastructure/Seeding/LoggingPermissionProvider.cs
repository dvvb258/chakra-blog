using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Constants;
using Chakra.Modules.Logging.Domain.Constants;

namespace Chakra.Modules.Logging.Infrastructure.Seeding;

/// <summary>
/// Declares RBAC permission metadata owned by the Logging module.
/// </summary>
public sealed class LoggingPermissionProvider : IPermissionDefinitionProvider
{
    /// <inheritdoc />
    public IReadOnlyList<PermissionMetadata> GetPermissions() =>
    [
        new(LoggingPermissions.AuditLogView, "View Audit Logs", "Logging", "Query system operation and exception audit logs."),
    ];
}
