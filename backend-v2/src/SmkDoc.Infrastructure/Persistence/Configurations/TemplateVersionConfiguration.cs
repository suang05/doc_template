using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class TemplateVersionConfiguration : IEntityTypeConfiguration<TemplateVersion>
{
    public void Configure(EntityTypeBuilder<TemplateVersion> builder)
    {
        builder.ToTable("template_versions");

        builder.HasKey(x => x.Id).HasName("pk_template_versions");
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.TenantId)
            .HasConversion(id => id.Value, val => new TenantId(val))
            .IsRequired();

        builder.Property(x => x.TemplateId)
            .HasConversion(id => id.Value, val => new TemplateId(val))
            .IsRequired();

        builder.Property(x => x.VersionNumber).IsRequired();
        builder.Property(x => x.Format).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(x => x.Sha256Hex)
            .HasColumnName("sha256_hex")
            .HasConversion(h => h.Value, val => Sha256Hash.Create(val))
            .HasColumnType("character(64)")
            .IsRequired();

        builder.Property(x => x.VariableSchema).HasColumnType("jsonb").IsRequired();
        builder.OwnsOne(x => x.RenderProfile, owned => owned.ToJson("render_profile"));

        var bindingsComparer = new ValueComparer<List<DatasetBinding>>(
            (left, right) => JsonSerializer.Serialize(left, PlatformJsonOptions.Default) == JsonSerializer.Serialize(right, PlatformJsonOptions.Default),
            list => JsonSerializer.Serialize(list, PlatformJsonOptions.Default).GetHashCode(StringComparison.Ordinal),
            list => JsonSerializer.Deserialize<List<DatasetBinding>>(JsonSerializer.Serialize(list, PlatformJsonOptions.Default), PlatformJsonOptions.Default) ?? new List<DatasetBinding>());

        builder.Ignore(x => x.DatasetBindings);
        builder.Property<List<DatasetBinding>>("_datasetBindings")
            .HasColumnName("dataset_bindings")
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, PlatformJsonOptions.Default),
                v => JsonSerializer.Deserialize<List<DatasetBinding>>(v, PlatformJsonOptions.Default) ?? new List<DatasetBinding>())
            .Metadata.SetValueComparer(bindingsComparer);

        builder.Property(x => x.PublishedAt);
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne<Tenant>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .HasConstraintName("fk_template_versions_tenants_tenant_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => new { x.TemplateId, x.VersionNumber })
            .IsUnique()
            .HasDatabaseName("uq_template_versions_template_id_version_number");

        builder.HasIndex(x => new { x.TemplateId, x.Status })
            .HasDatabaseName("ix_template_versions_template_id_status");
    }
}
