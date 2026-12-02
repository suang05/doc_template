using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class TenantMemberConfiguration : IEntityTypeConfiguration<TenantMember>
{
    public void Configure(EntityTypeBuilder<TenantMember> builder)
    {
        builder.ToTable("tenant_members");

        builder.HasKey(x => new { x.TenantId, x.UserId }).HasName("pk_tenant_members");

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.UserId)
            .HasConversion(id => id.Value, val => new UserId(val))
            .IsRequired();

        builder.Property(x => x.TenantRole).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.JoinedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_tenant_members_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.UserId)
            .HasDatabaseName("ix_tenant_members_user_id");
    }
}
