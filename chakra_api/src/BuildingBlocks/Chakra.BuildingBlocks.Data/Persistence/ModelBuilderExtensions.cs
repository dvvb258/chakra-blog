using System.Linq.Expressions;
using Chakra.BuildingBlocks.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Chakra.BuildingBlocks.Data.Persistence;

/// <summary>
/// EF Core model-building conventions shared by all ChakraCore modules.
/// </summary>
public static class ModelBuilderExtensions
{
    /// <summary>
    /// Applies default schema, Snowflake ID non-generation, event buffer exclusions,
    /// soft-delete query filter (<c>is_del = false</c>), and optimistic concurrency token conventions.
    /// </summary>
    /// <param name="modelBuilder">Model builder instance.</param>
    /// <param name="schema">Target PostgreSQL schema owned by the module.</param>
    public static void ApplyEntityConventions(this ModelBuilder modelBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);

        modelBuilder.HasDefaultSchema(schema);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            var clrType = entityType.ClrType;
            if (entityType.IsOwned())
            {
                continue;
            }

            if (typeof(Entity).IsAssignableFrom(clrType))
            {
                var builder = modelBuilder.Entity(clrType);
                builder.Property(nameof(Entity.Id)).ValueGeneratedNever();
                builder.Ignore(nameof(Entity.DomainEvents));
                builder.Ignore(nameof(Entity.IntegrationEvents));
            }

            if (typeof(AuditableEntity).IsAssignableFrom(clrType))
            {
                var builder = modelBuilder.Entity(clrType);
                builder.Property(nameof(AuditableEntity.IsDeleted))
                    .HasColumnName("is_del")
                    .HasDefaultValue(false);
                builder.Property(nameof(AuditableEntity.Version))
                    .IsConcurrencyToken();

                // Apply global soft-delete filter: e => !e.IsDeleted
                var parameter = Expression.Parameter(clrType, "e");
                var isDeletedProp = Expression.Property(parameter, nameof(AuditableEntity.IsDeleted));
                var notDeleted = Expression.Not(isDeletedProp);
                var filterLambda = Expression.Lambda(notDeleted, parameter);
                builder.HasQueryFilter(filterLambda);
            }
        }
    }
}
