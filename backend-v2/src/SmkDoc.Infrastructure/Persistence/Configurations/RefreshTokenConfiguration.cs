using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Identity;
using SmkDoc.Infrastructure.Persistence.Entities;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshTokenEntity>
{
    public void Configure(EntityTypeBuilder<RefreshTokenEntity> builder)
    {
        builder.ToTable("refresh_tokens");

        builder.HasKey(x => x.Id).HasName("pk_refresh_tokens");
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.UserId)
            .HasConversion(id => id.Value, val => new UserId(val))
            .IsRequired();
        builder.Property(x => x.FamilyId).IsRequired();
        builder.Property(x => x.TokenHash).HasColumnType("character(64)").IsRequired();
        builder.Property(x => x.ExpiresAt).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .HasPrincipalKey(u => u.Id)
            .HasConstraintName("fk_refresh_tokens_users_user_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RefreshTokenEntity>()
            .WithMany()
            .HasForeignKey(x => x.ReplacedById)
            .HasConstraintName("fk_refresh_tokens_refresh_tokens_replaced_by_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.TokenHash)
            .IsUnique()
            .HasDatabaseName("uq_refresh_tokens_token_hash");

        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("ix_refresh_tokens_family_id");
    }
}
