using Microsoft.EntityFrameworkCore;

namespace Chakra.BuildingBlocks.Data.Migrations;

/// <summary>
/// Descriptor recording a module <see cref="DbContext"/> type, its owned schema,
/// startup migration order, and target connection string name.
/// </summary>
/// <param name="DbContextType">Concrete <see cref="DbContext"/> type.</param>
/// <param name="Schema">Owned PostgreSQL schema.</param>
/// <param name="Order">Migration execution order (lower runs first).</param>
/// <param name="ConnectionName">Configured connection string name (defaults to <c>DefaultConnection</c>).</param>
public sealed record ModuleDbContextRegistration(
    Type DbContextType,
    string Schema,
    int Order,
    string ConnectionName = "DefaultConnection");
