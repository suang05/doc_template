using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(x => x.Id).HasName("pk_users");
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, val => new UserId(val))
            .ValueGeneratedNever();

        builder.Property(x => x.Email)
            .HasConversion(email => email.Value, val => EmailAddress.Create(val))
            .HasMaxLength(254)
            .IsRequired();

        builder.Property(x => x.PasswordHash).HasMaxLength(100).IsRequired();
        builder.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(x => x.SystemRole).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.Version).IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();

        builder.Navigation(x => x.Memberships)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(x => x.Memberships)
            .WithOne()
            .HasForeignKey(m => m.UserId)
            .HasConstraintName("fk_tenant_members_users_user_id")
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.Email)
            .IsUnique()
            .HasDatabaseName("uq_users_email");
    }
}
