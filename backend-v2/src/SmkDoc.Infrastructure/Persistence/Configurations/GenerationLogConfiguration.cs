using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class GenerationLogConfiguration : IEntityTypeConfiguration<GenerationLog>
{
    public void Configure(EntityTypeBuilder<GenerationLog> builder)
    {
        builder.ToTable(
            "generation_logs",
            table => table.HasCheckConstraint(
                "ck_generation_logs_payload_storage",
                "(payload_size_bytes <= 16384 AND payload_inline_json IS NOT NULL AND payload_storage_key IS NULL) "
                + "OR (payload_size_bytes > 16384 AND payload_inline_json IS NULL AND payload_storage_key IS NOT NULL)"));

        builder.HasKey(x => x.Id).HasName("pk_generation_logs");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new GenerationLogId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.DocumentId);
        builder.Property(x => x.DocumentJobId);
        builder.Property(x => x.TemplateSlug).HasMaxLength(100).IsRequired();
        builder.Property(x => x.TemplateVersionNumber).IsRequired();
        builder.Property(x => x.Pipeline)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.OutputFormat)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.CallerIdentity).HasMaxLength(150).IsRequired();
        builder.Property(x => x.PayloadSha256Hex)
            .HasColumnName("payload_sha256_hex")
            .HasConversion(h => h.Value, val => Sha256Hash.Create(val))
            .HasColumnType("character(64)")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.PayloadSizeBytes).IsRequired();
        builder.Property(x => x.PayloadInlineJson).HasColumnType("jsonb");
        builder.Property(x => x.PayloadStorageKey).HasMaxLength(500);
        builder.Property(x => x.RenderDurationMs).IsRequired();
        builder.Property(x => x.ErrorCode).HasMaxLength(80);
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_generation_logs_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id })
            .HasDatabaseName("ix_generation_logs_tenant_id_created_at");
    }
}
