using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.Modules.Logging.Domain.Constants;

namespace Chakra.Modules.Logging.Infrastructure.Seeding;

/// <summary>
/// Contributes default administrative menu seeds for the Logging module.
/// </summary>
public sealed class LoggingMenuSeedProvider : IMenuSeedProvider
{
    /// <inheritdoc />
    public IReadOnlyList<MenuSeedItem> GetMenuSeeds() =>
    [
        new("logging", null, "Logging", MenuType.Directory, "/logging", Icon: "file-text", SortOrder: 200),
        new("logging:audit-logs", "logging", "Audit Logs", MenuType.Page, "/logging/audit-logs", "logging/audit-logs/index", "history", LoggingPermissions.AuditLogView, 201),
    ];
}
