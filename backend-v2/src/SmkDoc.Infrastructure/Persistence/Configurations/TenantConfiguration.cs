using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");

        builder.HasKey(x => x.Id).HasName("pk_tenants");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.Slug)
            .HasConversion(slug => slug.Value, val => TenantSlug.Create(val))
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Name).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.OwnsOne(x => x.Quota, q => q.ToJson("quota"));
        builder.OwnsOne(x => x.WebhookConfig, w => w.ToJson("webhook_config"));

        builder.Ignore(x => x.AllowedEgressCidrs);
        var cidrComparer = new ValueComparer<List<string>>(
            (left, right) => left != null && right != null && left.SequenceEqual(right, StringComparer.Ordinal),
            list => list.Aggregate(0, (acc, item) => HashCode.Combine(acc, item.GetHashCode(StringComparison.Ordinal))),
            list => list.ToList());

        builder.Property<List<string>>("_allowedEgressCidrs")
            .HasColumnName("allowed_egress_cidrs")
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, PlatformJsonOptions.Default),
                v => JsonSerializer.Deserialize<List<string>>(v, PlatformJsonOptions.Default) ?? new List<string>())
            .Metadata.SetValueComparer(cidrComparer);

        builder.Property(x => x.Version).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.HasIndex(x => x.Slug)
            .IsUnique()
            .HasDatabaseName("uq_tenants_slug");
    }
}
