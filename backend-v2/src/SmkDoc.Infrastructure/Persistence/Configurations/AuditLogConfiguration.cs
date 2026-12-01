using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs");

        builder.HasKey(x => x.Id).HasName("pk_audit_logs");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new AuditLogId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(
                id => id.HasValue ? id.Value.Value : (Guid?)null,
                val => val.HasValue ? new TenantId(val.Value) : null);

        builder.Property(x => x.ActorType)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.CallerIdentity).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Action).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ResourceType).HasMaxLength(60).IsRequired();
        builder.Property(x => x.ResourceId).HasMaxLength(100).IsRequired();
        builder.Property(x => x.TraceId).HasMaxLength(100);
        builder.Property(x => x.MetadataJson).HasColumnType("jsonb");
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt })
            .HasDatabaseName("ix_audit_logs_tenant_id_created_at");
        builder.HasIndex(x => new { x.CallerIdentity, x.CreatedAt })
            .HasDatabaseName("ix_audit_logs_caller_identity_created_at");
    }
}
