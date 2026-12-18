using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Tenancy;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.Property(t => t.Name).HasMaxLength(Tenant.NameMaxLength);
        builder.Property(t => t.Country).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Currency).HasMaxLength(3).IsFixedLength();
        builder.Property(t => t.VatRate).HasPrecision(5, 2);
        builder.Property(t => t.TimeZone).HasMaxLength(64);
        builder.Property(t => t.DefaultLanguage).HasMaxLength(2).IsFixedLength();
        // Finds the one demo company without scanning every tenant.
        builder.HasIndex(t => t.IsDemo).HasFilter("[IsDemo] = 1");
        builder.ToTable(t => t.HasCheckConstraint("CK_Tenants_VatRate", "[VatRate] >= 0 AND [VatRate] < 100"));
    }
}

internal sealed class TenantMembershipConfiguration : IEntityTypeConfiguration<TenantMembership>
{
    public void Configure(EntityTypeBuilder<TenantMembership> builder)
    {
        builder.ToTable("TenantMemberships");
        builder.HasKey(m => new { m.TenantId, m.UserId });
        // One company per user in v1. The unique index also stops two parallel invitations from attaching one user twice.
        builder.HasIndex(m => m.UserId).IsUnique();
        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Identity.AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
