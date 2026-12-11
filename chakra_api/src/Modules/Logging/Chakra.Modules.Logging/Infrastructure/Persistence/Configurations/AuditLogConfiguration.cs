using Chakra.Modules.Logging.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Chakra.Modules.Logging.Infrastructure.Persistence.Configurations;

/// <summary>
/// EF Core configuration for <see cref="AuditLog"/> in <c>logging.audit_logs</c>.
/// </summary>
public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs", "logging");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.TraceId).HasMaxLength(64);
        builder.Property(x => x.Username).HasMaxLength(128);
        builder.Property(x => x.Action).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Resource).HasMaxLength(512);
        builder.Property(x => x.RequestPayload).HasMaxLength(4000);
        builder.Property(x => x.ErrorCode).HasMaxLength(128);
        builder.Property(x => x.ErrorMessage).HasMaxLength(512);
        builder.Property(x => x.Details).HasMaxLength(8000);
        builder.Property(x => x.IpAddress).HasMaxLength(64);
        builder.Property(x => x.OccurredAt).IsRequired();

        builder.HasIndex(x => x.OccurredAt);
        builder.HasIndex(x => x.TraceId);
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.IsSuccess);
    }
}
