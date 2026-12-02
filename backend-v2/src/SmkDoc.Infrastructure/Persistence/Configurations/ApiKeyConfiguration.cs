using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys");

        builder.HasKey(x => x.Id).HasName("pk_api_keys");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new ApiKeyId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.Name).HasMaxLength(120).IsRequired();
        builder.Property(x => x.KeyPrefix).HasMaxLength(12).IsRequired();
        builder.Property(x => x.SecretHmacHash).HasColumnType("character(64)").IsRequired();
        builder.Property(x => x.Scope).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Version).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_api_keys_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.KeyPrefix)
            .IsUnique()
            .HasDatabaseName("uq_api_keys_key_prefix");

        builder.HasIndex(x => x.TenantId)
            .HasDatabaseName("ix_api_keys_tenant_id");
    }
}
