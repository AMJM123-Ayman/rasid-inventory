using Microsoft.EntityFrameworkCore;
using Mizan.Domain.Warehouses;

namespace Mizan.Application.Abstractions;

/// <summary>
/// What use cases see of the database. EF Core's DbSet already is the repository, so this only
/// narrows the context to the sets the application works with.
/// </summary>
public interface IMizanDb
{
    DbSet<Warehouse> Warehouses { get; }

    /// <summary>Throws <see cref="UniqueConstraintException"/> when a unique index is violated.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
