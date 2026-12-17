using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Domain.Items;
using Rasid.Domain.Stock;

namespace Rasid.Application.Stock;

public enum StockStatus
{
    InStock,
    Low,
    Out,
}

public sealed record StockRow(
    Guid WarehouseId, string WarehouseCode, string WarehouseName,
    Guid ItemId, string Sku, string NameAr, string? NameEn, Unit Unit,
    decimal Quantity, decimal ReorderLevel)
{
    public StockStatus Status => Quantity == 0 ? StockStatus.Out : Quantity <= ReorderLevel ? StockStatus.Low : StockStatus.InStock;
}

public sealed record StockCounts(int All, int Low, int Out)
{
    public int InStock => All - Low - Out;
}

public sealed record StockPage(PagedResult<StockRow> Rows, StockCounts Counts);

public sealed record StockFilter(Guid? WarehouseId = null, string? Search = null, StockStatus? Status = null);

public sealed record MovementRow(
    Guid Id, DateTimeOffset CreatedAtUtc, MovementType Type, decimal Quantity, string? Reference,
    Guid WarehouseId, string WarehouseCode, Guid ItemId, string Sku, string NameAr, string? NameEn, Guid OperationId);

/// <summary>Sale value of the stock held, for one item or one warehouse.</summary>
public sealed record ValueShare(string Code, string NameAr, string? NameEn, decimal Value);

/// <summary>Numbers for the top of the stock page. Values use sale prices: the app has no purchase cost yet.</summary>
public sealed record StockOverview(
    decimal TotalValue,
    IReadOnlyList<ValueShare> TopItems,
    IReadOnlyList<ValueShare> Warehouses,
    int ItemCount,
    StockCounts Counts,
    IReadOnlyList<StockRow> NeedsReorder,
    int NeedsReorderTotal);

public sealed class StockQueries(IRasidDb db)
{
    public const int OverviewListSize = 5;

    public async Task<StockOverview> OverviewAsync(CancellationToken ct)
    {
        var rows =
            from b in db.StockBalances.AsNoTracking()
            join i in db.Items.AsNoTracking() on b.ItemId equals i.Id
            join w in db.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
            select new { b, i, w };

        var byItem = await rows
            .GroupBy(r => new { r.i.Sku, r.i.NameAr, r.i.NameEn })
            .Select(g => new ValueShare(g.Key.Sku, g.Key.NameAr, g.Key.NameEn, g.Sum(r => r.b.Quantity * r.i.SalePrice)))
            .ToListAsync(ct);

        var byWarehouse = await rows
            .GroupBy(r => new { r.w.Code, r.w.Name })
            .Select(g => new ValueShare(g.Key.Code, g.Key.Name, null, g.Sum(r => r.b.Quantity * r.i.SalePrice)))
            .ToListAsync(ct);

        var counts = await rows
            .GroupBy(_ => 1)
            .Select(g => new StockCounts(
                g.Count(),
                g.Count(r => r.b.Quantity > 0 && r.b.Quantity <= r.i.ReorderLevel),
                g.Count(r => r.b.Quantity == 0)))
            .SingleOrDefaultAsync(ct) ?? new StockCounts(0, 0, 0);

        var (needsReorder, needsReorderTotal) = await NeedsReorderAsync(OverviewListSize, ct);

        return new StockOverview(
            byItem.Sum(v => v.Value),
            [.. byItem.Where(v => v.Value > 0).OrderByDescending(v => v.Value).Take(OverviewListSize)],
            [.. byWarehouse.OrderByDescending(v => v.Value)],
            byItem.Count,
            counts,
            needsReorder,
            needsReorderTotal);
    }

    /// <summary>Balances at or below the item's minimum, worst first, and how many there are in all.</summary>
    public async Task<(IReadOnlyList<StockRow> Rows, int Total)> NeedsReorderAsync(int take, CancellationToken ct)
    {
        var reorder =
            from b in db.StockBalances.AsNoTracking()
            join i in db.Items.AsNoTracking() on b.ItemId equals i.Id
            join w in db.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
            where b.Quantity <= i.ReorderLevel
            select new { b, i, w };

        var rows = await reorder
            // Empty shelves first, then the ones furthest below their minimum.
            .OrderBy(r => r.b.Quantity == 0 ? 0 : 1)
            .ThenBy(r => r.b.Quantity / (r.i.ReorderLevel == 0 ? 1 : r.i.ReorderLevel))
            .ThenBy(r => r.i.Sku)
            .ThenBy(r => r.w.Code)
            .Take(take)
            .Select(r => new StockRow(r.w.Id, r.w.Code, r.w.Name, r.i.Id, r.i.Sku, r.i.NameAr, r.i.NameEn, r.i.Unit, r.b.Quantity, r.i.ReorderLevel))
            .ToListAsync(ct);

        return (rows, await reorder.CountAsync(ct));
    }

    /// <summary>Balances with item and warehouse, plus how many rows each status filter would show.</summary>
    public async Task<StockPage> BalancesAsync(StockFilter filter, PageRequest page, CancellationToken ct)
    {
        var rows =
            from b in db.StockBalances.AsNoTracking()
            join i in db.Items.AsNoTracking() on b.ItemId equals i.Id
            join w in db.Warehouses.AsNoTracking() on b.WarehouseId equals w.Id
            select new { b, i, w };

        if (filter.WarehouseId is { } warehouseId)
        {
            rows = rows.Where(r => r.b.WarehouseId == warehouseId);
        }

        if (ItemService.Normalize(filter.Search) is { } q)
        {
            rows = rows.Where(r => r.i.Sku.Contains(q) || r.i.NameAr.Contains(q) || (r.i.NameEn != null && r.i.NameEn.Contains(q)));
        }

        // One query for the three counts, before the status filter narrows the rows.
        var counts = await rows
            .GroupBy(_ => 1)
            .Select(g => new StockCounts(
                g.Count(),
                g.Count(r => r.b.Quantity > 0 && r.b.Quantity <= r.i.ReorderLevel),
                g.Count(r => r.b.Quantity == 0)))
            .SingleOrDefaultAsync(ct) ?? new StockCounts(0, 0, 0);

        rows = filter.Status switch
        {
            StockStatus.Out => rows.Where(r => r.b.Quantity == 0),
            StockStatus.Low => rows.Where(r => r.b.Quantity > 0 && r.b.Quantity <= r.i.ReorderLevel),
            StockStatus.InStock => rows.Where(r => r.b.Quantity > r.i.ReorderLevel),
            _ => rows,
        };

        var total = filter.Status switch
        {
            StockStatus.Out => counts.Out,
            StockStatus.Low => counts.Low,
            null => counts.All,
            _ => await rows.CountAsync(ct),
        };

        var items = await rows
            .OrderBy(r => r.i.Sku).ThenBy(r => r.w.Code).ThenBy(r => r.b.WarehouseId)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(r => new StockRow(r.w.Id, r.w.Code, r.w.Name, r.i.Id, r.i.Sku, r.i.NameAr, r.i.NameEn, r.i.Unit, r.b.Quantity, r.i.ReorderLevel))
            .ToListAsync(ct);

        return new StockPage(new PagedResult<StockRow>(items, total, page.Page, page.PageSize), counts);
    }

    public async Task<PagedResult<MovementRow>> MovementsAsync(Guid? itemId, Guid? warehouseId, PageRequest page, CancellationToken ct)
    {
        var movements = db.StockMovements.AsNoTracking();
        if (itemId is { } item)
        {
            movements = movements.Where(m => m.ItemId == item);
        }

        if (warehouseId is { } warehouse)
        {
            movements = movements.Where(m => m.WarehouseId == warehouse);
        }

        var total = await movements.CountAsync(ct);
        var rows = await (
                from m in movements
                join i in db.Items.AsNoTracking() on m.ItemId equals i.Id
                join w in db.Warehouses.AsNoTracking() on m.WarehouseId equals w.Id
                orderby m.CreatedAtUtc descending, m.Id descending
                select new MovementRow(m.Id, m.CreatedAtUtc, m.Type, m.Quantity, m.Reference, w.Id, w.Code, i.Id, i.Sku, i.NameAr, i.NameEn, m.OperationId))
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(ct);

        return new PagedResult<MovementRow>(rows, total, page.Page, page.PageSize);
    }

    /// <summary>Active warehouses and items, for the pickers on the movement forms.</summary>
    public async Task<(IReadOnlyList<(Guid Id, string Code, string Name)> Warehouses, IReadOnlyList<(Guid Id, string Sku, string NameAr, string? NameEn)> Items)> ChoicesAsync(CancellationToken ct)
    {
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderBy(w => w.Code)
            .Select(w => new { w.Id, w.Code, w.Name }).ToListAsync(ct);
        var items = await db.Items.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Sku)
            .Select(i => new { i.Id, i.Sku, i.NameAr, i.NameEn }).ToListAsync(ct);
        return ([.. warehouses.Select(w => (w.Id, w.Code, w.Name))], [.. items.Select(i => (i.Id, i.Sku, i.NameAr, i.NameEn))]);
    }

    public async Task<decimal> BalanceAsync(Guid warehouseId, Guid itemId, CancellationToken ct) =>
        await db.StockBalances.AsNoTracking()
            .Where(b => b.WarehouseId == warehouseId && b.ItemId == itemId)
            .Select(b => (decimal?)b.Quantity)
            .SingleOrDefaultAsync(ct) ?? 0m;
}
