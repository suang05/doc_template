using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class DocumentJobConfiguration : IEntityTypeConfiguration<DocumentJob>
{
    public void Configure(EntityTypeBuilder<DocumentJob> builder)
    {
        builder.ToTable("document_jobs");

        builder.HasKey(x => x.Id).HasName("pk_document_jobs");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new DocumentJobId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.TemplateId).IsRequired();
        builder.Property(x => x.TemplateVersionNumber).IsRequired();
        builder.Property(x => x.OutputFormat)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        builder.Property(x => x.TotalCount).IsRequired();
        builder.Property(x => x.SucceededCount).IsRequired();
        builder.Property(x => x.FailedCount).IsRequired();
        builder.Property(x => x.BundleAsZip).IsRequired();
        builder.Property(x => x.ArchiveStorageKey).HasMaxLength(500);
        builder.Property(x => x.ManifestStorageKey).HasMaxLength(500);
        builder.Property(x => x.CancelRequested).IsRequired();
        builder.Property(x => x.AttemptCount).IsRequired();
        builder.Property(x => x.NextAvailableAt).IsRequired();
        builder.Property(x => x.LeaseOwner).HasMaxLength(150);
        builder.Property(x => x.LeaseExpiresAt);
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
        builder.Property(x => x.CompletedAt);

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_document_jobs_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(i => i.DocumentJobId)
            .HasConstraintName("fk_document_job_items_document_jobs_document_job_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Items)
            .HasField("_items")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.Status, x.NextAvailableAt, x.LeaseExpiresAt })
            .HasDatabaseName("ix_document_jobs_status_next_available_at_lease_expires_at");

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt, x.Id })
            .HasDatabaseName("ix_document_jobs_tenant_id_created_at_id");
    }
}
