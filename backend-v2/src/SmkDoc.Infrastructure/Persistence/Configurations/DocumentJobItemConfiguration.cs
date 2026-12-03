using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class DocumentJobItemConfiguration : IEntityTypeConfiguration<DocumentJobItem>
{
    public void Configure(EntityTypeBuilder<DocumentJobItem> builder)
    {
        builder.ToTable("document_job_items");

        builder.HasKey(x => x.Id).HasName("pk_document_job_items");
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.DocumentJobId)
            .HasConversion(id => id.Value, val => new DocumentJobId(val))
            .IsRequired();

        builder.Property(x => x.ItemIndex).IsRequired();
        builder.Property(x => x.DocumentRef).HasMaxLength(150).IsRequired();
        builder.Property(x => x.VariablesJson).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(x => x.DocumentId);
        builder.Property(x => x.ErrorCode).HasMaxLength(80);
        builder.Property(x => x.ErrorDetail).HasMaxLength(1000);
        builder.Property(x => x.RenderDurationMs);
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_document_job_items_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.DocumentJobId, x.ItemIndex })
            .IsUnique()
            .HasDatabaseName("uq_document_job_items_job_id_item_index");
    }
}
