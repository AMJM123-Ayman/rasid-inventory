using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rasid.Domain.Audit;
using Rasid.Domain.Tenancy;

namespace Rasid.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.Property(a => a.Id).ValueGeneratedNever();
        builder.Property(a => a.Entity).HasMaxLength(AuditEntry.EntityMaxLength).IsUnicode(false);
        builder.Property(a => a.EntityId).HasMaxLength(AuditEntry.EntityIdMaxLength).IsUnicode(false);
        builder.Property(a => a.Label).HasMaxLength(AuditEntry.LabelMaxLength);
        builder.Property(a => a.Action).HasMaxLength(AuditEntry.ActionMaxLength).IsUnicode(false);
        // The log page reads newest first per company, optionally for one kind of record.
        builder.HasIndex(a => new { a.TenantId, a.AtUtc, a.Id }).IsDescending(false, true, true);
        builder.HasIndex(a => new { a.TenantId, a.Entity, a.AtUtc }).IsDescending(false, false, true);
        builder.HasOne<Tenant>().WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Restrict);
        builder.ToTable(t => t.HasCheckConstraint("CK_AuditEntries_ChangesIsJson", "ISJSON([Changes]) = 1"));
    }
}
