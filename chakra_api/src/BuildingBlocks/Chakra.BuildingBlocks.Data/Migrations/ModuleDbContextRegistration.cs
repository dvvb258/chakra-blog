using Microsoft.EntityFrameworkCore;

namespace Chakra.BuildingBlocks.Data.Migrations;

/// <summary>
/// Descriptor recording a module <see cref="DbContext"/> type and its startup migration order.
/// </summary>
/// <param name="DbContextType">Concrete <see cref="DbContext"/> type.</param>
/// <param name="Schema">Owned PostgreSQL schema.</param>
/// <param name="Order">Migration execution order (lower runs first).</param>
public sealed record ModuleDbContextRegistration(Type DbContextType, string Schema, int Order);
