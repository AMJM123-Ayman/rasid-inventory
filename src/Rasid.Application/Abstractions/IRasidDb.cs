using Microsoft.EntityFrameworkCore;
using Rasid.Domain.Items;
using Rasid.Domain.Stock;
using Rasid.Domain.Warehouses;

namespace Rasid.Application.Abstractions;

/// <summary>
/// What use cases see of the database. EF Core's DbSet already is the repository, so this only
/// narrows the context to the sets the application works with.
/// </summary>
public interface IRasidDb
{
    DbSet<Warehouse> Warehouses { get; }

    DbSet<Item> Items { get; }

    DbSet<StockBalance> StockBalances { get; }

    DbSet<StockMovement> StockMovements { get; }

    /// <summary>Throws <see cref="UniqueConstraintException"/> when a unique index is violated.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
