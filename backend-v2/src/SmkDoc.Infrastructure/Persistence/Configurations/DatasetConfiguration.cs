using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class DatasetConfiguration : IEntityTypeConfiguration<Dataset>
{
    public void Configure(EntityTypeBuilder<Dataset> builder)
    {
        builder.ToTable("datasets");

        builder.HasKey(x => x.Id).HasName("pk_datasets");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new DatasetId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.DataConnectionId)
            .HasConversion(id => id.Value, val => new DataConnectionId(val))
            .IsRequired();

        builder.Property(x => x.Alias)
            .HasConversion(a => a.Value, val => DatasetAlias.Create(val))
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Name).HasMaxLength(160).IsRequired();
        builder.Property(x => x.SqlQueryTemplate).HasColumnType("text").IsRequired();
        builder.Property(x => x.ParameterSchema).HasColumnType("jsonb").IsRequired();
        builder.Property(x => x.CacheTtlSeconds).IsRequired();
        builder.Property(x => x.Version).IsConcurrencyToken().IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_datasets_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<DataConnection>()
            .WithMany()
            .HasForeignKey(x => x.DataConnectionId)
            .HasConstraintName("fk_datasets_data_connections_data_connection_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TenantId, x.Alias })
            .IsUnique()
            .HasDatabaseName("uq_datasets_tenant_id_alias");
    }
}
