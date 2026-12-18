using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Audit;
using Rasid.Domain.Customers;
using Rasid.Domain.Invitations;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;
using Rasid.Domain.Reports;
using Rasid.Domain.Stock;
using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;
using Rasid.Infrastructure.Identity;
using Rasid.Infrastructure.Persistence.Configurations;

namespace Rasid.Infrastructure.Persistence;

public sealed class RasidDbContext(DbContextOptions<RasidDbContext> options, ICurrentTenant currentTenant)
    : IdentityUserContext<AppUser, Guid>(options), IRasidDb
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantMembership> Memberships => Set<TenantMembership>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<DailySummary> DailySummaries => Set<DailySummary>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    internal DbSet<DocumentCounter> DocumentCounters => Set<DocumentCounter>();
    internal DbSet<Security.DataProtectionKey> DataProtectionKeys => Set<Security.DataProtectionKey>();

    // Read by the query filters on every query. Null when there is no company, and a non-null
    // TenantId column never equals null, so the filters then match nothing.
    private Guid? CurrentTenantId => currentTenant.HasTenant ? currentTenant.TenantId : null;

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation())
        {
            throw new UniqueConstraintException("A unique index was violated.", e);
        }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(RasidDbContext).Assembly);

        foreach (var entityType in builder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType)))
        {
            typeof(RasidDbContext)
                .GetMethod(nameof(FilterByTenant), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(entityType.ClrType)
                .Invoke(this, [builder]);
        }
    }

    private void FilterByTenant<T>(ModelBuilder builder)
        where T : class, ITenantOwned =>
        builder.Entity<T>().HasQueryFilter(e => e.TenantId == CurrentTenantId);
}
