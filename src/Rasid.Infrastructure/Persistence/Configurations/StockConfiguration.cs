using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Items;
using Rasid.Domain.Stock;
using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;
using Rasid.Infrastructure.Identity;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class StockBalanceConfiguration : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> builder)
    {
        builder.HasKey(b => new { b.WarehouseId, b.ItemId });
        builder.Property(b => b.Quantity).HasPrecision(18, 3);
        // The last line of defence: even a bug in StockService cannot leave a negative balance.
        builder.ToTable(t => t.HasCheckConstraint("CK_StockBalances_Quantity", "[Quantity] >= 0"));
        builder.HasIndex(b => new { b.TenantId, b.ItemId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(b => b.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(b => b.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(b => b.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Quantity).HasPrecision(18, 3);
        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Reference).HasMaxLength(StockMovement.ReferenceMaxLength);
        builder.ToTable(t => t.HasCheckConstraint("CK_StockMovements_Quantity", "[Quantity] <> 0"));
        // The movements list is read per company, newest first, optionally for one item or warehouse.
        builder.HasIndex(m => new { m.TenantId, m.CreatedAtUtc });
        builder.HasIndex(m => new { m.TenantId, m.ItemId, m.CreatedAtUtc });
        builder.HasIndex(m => new { m.WarehouseId, m.ItemId });
        builder.HasOne<Tenant>().WithMany().HasForeignKey(m => m.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(m => m.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Item>().WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
