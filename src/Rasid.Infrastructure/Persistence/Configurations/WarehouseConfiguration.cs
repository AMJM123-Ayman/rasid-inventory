using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.Code).HasMaxLength(Warehouse.CodeMaxLength);
        builder.Property(w => w.Name).HasMaxLength(Warehouse.NameMaxLength);
        builder.Property(w => w.Version).IsRowVersion();
        builder.HasIndex(w => new { w.TenantId, w.Code }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(w => w.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
