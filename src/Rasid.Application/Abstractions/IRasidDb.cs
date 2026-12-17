using Microsoft.EntityFrameworkCore;
using Rasid.Domain.Customers;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;
using Rasid.Domain.Reports;
using Rasid.Domain.Stock;
using Rasid.Domain.Tenancy;
using Rasid.Domain.Warehouses;

namespace Rasid.Application.Abstractions;

/// <summary>
/// What use cases see of the database. EF Core's DbSet already is the repository, so this only
/// narrows the context to the sets the application works with.
/// </summary>
public interface IRasidDb
{
    /// <summary>Not filtered by company: read the current one by its id.</summary>
    DbSet<Tenant> Tenants { get; }

    DbSet<Warehouse> Warehouses { get; }

    DbSet<Item> Items { get; }

    DbSet<StockBalance> StockBalances { get; }

    DbSet<StockMovement> StockMovements { get; }

    DbSet<Customer> Customers { get; }

    DbSet<Invoice> Invoices { get; }

    DbSet<DailySummary> DailySummaries { get; }

    /// <summary>Throws <see cref="UniqueConstraintException"/> when a unique index is violated.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
