using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Persistence.Entities;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");

        builder.HasKey(x => x.Id).HasName("pk_idempotency_records");
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.CredentialId).HasMaxLength(150).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(128).IsRequired();
        builder.Property(x => x.PayloadFingerprint).HasColumnType("character(64)").IsRequired();
        builder.Property(x => x.Status).HasMaxLength(20).IsRequired();
        builder.Property(x => x.LockedUntil).IsRequired();
        builder.Property(x => x.ResponseJson).HasColumnType("jsonb");
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();

        builder.HasIndex(x => new { x.TenantId, x.CredentialId, x.IdempotencyKey })
            .IsUnique()
            .HasDatabaseName("uq_idempotency_records_tenant_id_credential_id_key");

        builder.HasIndex(x => x.ExpiresAt)
            .HasDatabaseName("ix_idempotency_records_expires_at");
    }
}
