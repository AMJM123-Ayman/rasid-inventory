using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Mizan.Application.Abstractions;
using Mizan.Domain.Tenancy;

namespace Mizan.Infrastructure.Tenancy;

/// <summary>
/// Guards writes. The query filter does not stop a row that was loaded with IgnoreQueryFilters,
/// or attached by hand, from being updated or deleted, so every save is checked here too.
/// </summary>
public sealed class TenantIsolationInterceptor(ICurrentTenant tenant) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Check(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Check(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Check(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        foreach (var entry in context.ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Added)
            {
                CheckAdded(entry);
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                CheckExisting(entry);
            }
        }
    }

    private void CheckAdded(EntityEntry<ITenantOwned> entry)
    {
        var name = entry.Metadata.ShortName();
        if (!tenant.HasTenant)
        {
            throw new InvalidOperationException($"Cannot add {name} without a company in context.");
        }

        var tenantId = entry.Property(e => e.TenantId);
        if (tenantId.CurrentValue == Guid.Empty)
        {
            tenantId.CurrentValue = tenant.TenantId;
        }
        else if (tenantId.CurrentValue != tenant.TenantId)
        {
            throw new TenantIdChangedException($"{name} was added for another company.");
        }
    }

    private void CheckExisting(EntityEntry<ITenantOwned> entry)
    {
        var name = entry.Metadata.ShortName();
        if (!tenant.HasTenant)
        {
            throw new InvalidOperationException($"Cannot change {name} without a company in context.");
        }

        var tenantId = entry.Property(e => e.TenantId);
        if (tenantId.OriginalValue != tenant.TenantId)
        {
            throw new TenantIdChangedException($"{name} belongs to another company.");
        }

        // Compare values, not IsModified: Update() marks every property modified, TenantId included.
        if (entry.State is EntityState.Modified && tenantId.CurrentValue != tenantId.OriginalValue)
        {
            throw new TenantIdChangedException($"{name} cannot move to another company.");
        }
    }
}
