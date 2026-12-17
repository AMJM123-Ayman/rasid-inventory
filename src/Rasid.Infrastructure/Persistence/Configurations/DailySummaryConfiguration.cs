using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Reports;
using Rasid.Domain.Tenancy;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class DailySummaryConfiguration : IEntityTypeConfiguration<DailySummary>
{
    public void Configure(EntityTypeBuilder<DailySummary> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.SalesTotal).HasPrecision(18, 2);
        // One row per company per day: if two copies of the job run at once, the second insert fails instead of doubling a day.
        builder.HasIndex(s => new { s.TenantId, s.Day }).IsUnique();
        builder.HasOne<Tenant>().WithMany().HasForeignKey(s => s.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("CK_DailySummaries_NotNegative", "[SalesTotal] >= 0 AND [InvoiceCount] >= 0 AND [LowStockCount] >= 0"));
    }
}
