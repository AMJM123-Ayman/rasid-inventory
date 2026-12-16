using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Items;
using Rasid.Domain.Tenancy;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class ItemConfiguration : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> builder)
    {
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Sku).HasMaxLength(Item.SkuMaxLength);
        builder.Property(i => i.NameAr).HasMaxLength(Item.NameMaxLength);
        builder.Property(i => i.NameEn).HasMaxLength(Item.NameMaxLength);
        builder.Property(i => i.Unit).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.SalePrice).HasPrecision(18, 2);
        builder.Property(i => i.ReorderLevel).HasPrecision(18, 3);
        builder.Property(i => i.Version).IsRowVersion();
        builder.HasIndex(i => new { i.TenantId, i.Sku }).IsUnique();
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Items_SalePrice", "[SalePrice] >= 0");
            t.HasCheckConstraint("CK_Items_ReorderLevel", "[ReorderLevel] >= 0");
        });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(i => i.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
