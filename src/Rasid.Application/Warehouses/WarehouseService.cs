using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Domain.Warehouses;

namespace Rasid.Application.Warehouses;

public sealed record WarehouseDto(Guid Id, string Code, string Name, bool IsActive, string Version);

public sealed record SaveWarehouse(string Code, string Name, bool IsActive = true);

public abstract record SaveResult<T>
{
    public sealed record Saved(T Value) : SaveResult<T>;

    public sealed record NotFound : SaveResult<T>;

    public sealed record Duplicate : SaveResult<T>;

    /// <summary>Someone else saved the record after the caller read it.</summary>
    public sealed record Stale : SaveResult<T>;
}

public sealed class WarehouseService(IRasidDb db)
{
    public async Task<PagedResult<WarehouseDto>> ListAsync(PageRequest page, CancellationToken ct)
    {
        var query = db.Warehouses.AsNoTracking();
        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(w => w.Code).ThenBy(w => w.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(w => new WarehouseDto(w.Id, w.Code, w.Name, w.IsActive, Convert.ToBase64String(w.Version)))
            .ToListAsync(ct);

        return new PagedResult<WarehouseDto>(items, total, page.Page, page.PageSize);
    }

    public Task<WarehouseDto?> GetAsync(Guid id, CancellationToken ct) =>
        db.Warehouses.AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => new WarehouseDto(w.Id, w.Code, w.Name, w.IsActive, Convert.ToBase64String(w.Version)))
            .SingleOrDefaultAsync(ct);

    public async Task<SaveResult<WarehouseDto>> CreateAsync(SaveWarehouse request, CancellationToken ct)
    {
        var warehouse = Warehouse.Create(request.Code, request.Name);
        if (!request.IsActive)
        {
            warehouse.Update(request.Code, request.Name, isActive: false);
        }

        db.Warehouses.Add(warehouse);
        return await SaveAsync(warehouse, ct);
    }

    public async Task<SaveResult<WarehouseDto>> UpdateAsync(Guid id, SaveWarehouse request, byte[] version, CancellationToken ct)
    {
        var warehouse = await db.Warehouses.SingleOrDefaultAsync(w => w.Id == id, ct);
        if (warehouse is null)
        {
            return new SaveResult<WarehouseDto>.NotFound();
        }

        if (!warehouse.Version.AsSpan().SequenceEqual(version))
        {
            return new SaveResult<WarehouseDto>.Stale();
        }

        warehouse.Update(request.Code, request.Name, request.IsActive);
        return await SaveAsync(warehouse, ct);
    }

    private async Task<SaveResult<WarehouseDto>> SaveAsync(Warehouse warehouse, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            return new SaveResult<WarehouseDto>.Duplicate();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Changed between our read and our write: the row version in the UPDATE no longer matched.
            return new SaveResult<WarehouseDto>.Stale();
        }

        return new SaveResult<WarehouseDto>.Saved(
            new WarehouseDto(warehouse.Id, warehouse.Code, warehouse.Name, warehouse.IsActive, Convert.ToBase64String(warehouse.Version)));
    }
}
