using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("documents");

        builder.HasKey(x => x.Id).HasName("pk_documents");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new DocumentId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.DocumentRef).HasMaxLength(150).IsRequired();
        builder.Property(x => x.TemplateId).IsRequired();
        builder.Property(x => x.LatestVersionNumber).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_documents_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Versions)
            .WithOne()
            .HasForeignKey(v => v.DocumentId)
            .HasConstraintName("fk_document_versions_documents_document_id")
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Versions)
            .HasField("_versions")
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(x => new { x.TenantId, x.DocumentRef })
            .IsUnique()
            .HasDatabaseName("uq_documents_tenant_id_document_ref");

        builder.HasIndex(x => new { x.TenantId, x.CreatedAt })
            .HasDatabaseName("ix_documents_tenant_id_created_at");
    }
}
