using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class FontConfiguration : IEntityTypeConfiguration<Font>
{
    public void Configure(EntityTypeBuilder<Font> builder)
    {
        builder.ToTable("fonts");

        builder.HasKey(x => x.Id).HasName("pk_fonts");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new FontId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.Slug)
            .HasConversion(s => s.Value, val => FontSlug.Create(val))
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(x => x.FileExt).HasMaxLength(10).IsRequired();
        builder.Property(x => x.FamilyName).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Weight).IsRequired();
        builder.Property(x => x.Style).HasMaxLength(20).IsRequired();
        builder.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256Hex)
            .HasColumnName("sha256_hex")
            .HasConversion(h => h.Value, val => Sha256Hash.Create(val))
            .HasColumnType("character(64)")
            .IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_fonts_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.FamilyName, x.Weight, x.Style })
            .IsUnique()
            .HasDatabaseName("uq_fonts_tenant_id_family_weight_style");

        builder.HasIndex(x => new { x.TenantId, x.Slug })
            .IsUnique()
            .HasDatabaseName("uq_fonts_tenant_id_slug");
    }
}
