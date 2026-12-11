using Chakra.BuildingBlocks.Core.Abstractions;
using Chakra.BuildingBlocks.Core.Application.Results;
using Chakra.Modules.System.Application.Abstractions;

namespace Chakra.Modules.System.Application.Menus;

/// <summary>
/// Shared tree-cycle, depth, and permission-code validation helpers for menu creation and hierarchy updates.
/// </summary>
internal static class MenuHierarchyHelper
{
    internal const int MaxTreeDepth = 32;

    internal static Result? ValidateAncestorChain(
        long? movingNodeId,
        long targetParentId,
        Dictionary<long, long?> parentLinks,
        out int parentDepth)
    {
        parentDepth = 0;
        if (!parentLinks.ContainsKey(targetParentId))
        {
            return Result.NotFound("IDENTITY.PARENT_MENU_NOT_FOUND", "Parent menu was not found.");
        }

        var visited = new HashSet<long>();
        if (movingNodeId.HasValue)
        {
            visited.Add(movingNodeId.Value);
        }

        long? cursor = targetParentId;
        while (cursor.HasValue)
        {
            if (!visited.Add(cursor.Value))
            {
                return Result.Validation(
                    "IDENTITY.MENU_CYCLE_DETECTED",
                    "Cannot move a menu under itself or one of its descendants.");
            }

            if (++parentDepth > MaxTreeDepth)
            {
                return Result.Validation(
                    "IDENTITY.MENU_DEPTH_EXCEEDED",
                    $"Menu hierarchy depth cannot exceed {MaxTreeDepth} levels.");
            }

            cursor = parentLinks.TryGetValue(cursor.Value, out var nextParentId) ? nextParentId : null;
        }

        return null;
    }

    internal static int ComputeSubtreeDepth(long rootId, Dictionary<long, long?> parentLinks)
    {
        var childrenLookup = parentLinks
            .Where(kvp => kvp.Value.HasValue)
            .GroupBy(kvp => kvp.Value!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Key).ToList());

        var visited = new HashSet<long> { rootId };
        var queue = new Queue<(long Id, int Depth)>();
        queue.Enqueue((rootId, 1));
        var maxSeen = 1;

        while (queue.Count > 0)
        {
            var (currentId, depth) = queue.Dequeue();
            if (depth > maxSeen)
            {
                maxSeen = depth;
            }

            if (depth > MaxTreeDepth || !childrenLookup.TryGetValue(currentId, out var children))
            {
                continue;
            }

            foreach (var childId in children)
            {
                if (visited.Add(childId))
                {
                    queue.Enqueue((childId, depth + 1));
                }
            }
        }

        return maxSeen;
    }

    internal static Result? ValidatePermissionCode(
        string? permissionCode,
        IEnumerable<IPermissionDefinitionProvider> permissionProviders)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
        {
            return null;
        }

        var trimmed = permissionCode.Trim();
        var validCodes = IdentityAuthorityGuard.CollectPermissionCodes(permissionProviders);

        if (!validCodes.Contains(trimmed))
        {
            return Result.Validation(
                "IDENTITY.UNKNOWN_PERMISSION_CODE",
                $"Unknown permission code '{trimmed}'.");
        }

        return null;
    }
}
