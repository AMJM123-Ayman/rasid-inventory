using System.Data.SqlTypes;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Stock;
using Rasid.Infrastructure.Persistence;

namespace Rasid.Infrastructure.Stock;

public sealed record BalanceDto(Guid WarehouseId, Guid ItemId, decimal Quantity);

public abstract record StockResult
{
    public sealed record Done(Guid OperationId, IReadOnlyList<BalanceDto> Balances) : StockResult;

    /// <summary>The warehouse or item does not exist in this company.</summary>
    public sealed record NotFound : StockResult;

    public sealed record Inactive : StockResult;

    /// <summary>Not enough stock to take. Nothing was saved.</summary>
    public sealed record Shortage(decimal Available) : StockResult;

    /// <summary>The balance moved after the user counted. Nothing was saved; count again.</summary>
    public sealed record BalanceChanged(decimal Current) : StockResult;

    public sealed record NoChange : StockResult;

    public sealed record SameWarehouse : StockResult;
}

/// <summary>
/// Every change to stock goes through here: a movement row and the balance change in one transaction.
/// Balances are changed with single conditional SQL statements, so two sales that both fit both succeed
/// and a shortage is the only reason to refuse (ADR 0005).
/// </summary>
public sealed class StockService(RasidDbContext db, ICurrentTenant tenant, TimeProvider time)
{
    private const int DeadlockVictim = 1205;
    private const int Attempts = 3;

    public Task<StockResult> ReceiveAsync(Guid warehouseId, Guid itemId, decimal quantity, string? reference, CancellationToken ct) =>
        RunAsync([warehouseId], itemId, async (operation, ct) =>
        {
            await AddAsync(warehouseId, itemId, quantity, ct);
            Record(operation, warehouseId, itemId, quantity, MovementType.Receipt, reference);
            return null;
        }, ct);

    public Task<StockResult> IssueAsync(Guid warehouseId, Guid itemId, decimal quantity, string? reference, CancellationToken ct) =>
        RunAsync([warehouseId], itemId, async (operation, ct) =>
        {
            if (!await TryTakeAsync(warehouseId, itemId, quantity, ct))
            {
                return new StockResult.Shortage(await CurrentAsync(warehouseId, itemId, ct));
            }

            Record(operation, warehouseId, itemId, -quantity, MovementType.Issue, reference);
            return null;
        }, ct);

    public Task<StockResult> TransferAsync(Guid fromWarehouseId, Guid toWarehouseId, Guid itemId, decimal quantity, string? reference, CancellationToken ct)
    {
        if (fromWarehouseId == toWarehouseId)
        {
            return Task.FromResult<StockResult>(new StockResult.SameWarehouse());
        }

        return RunAsync([fromWarehouseId, toWarehouseId], itemId, async (operation, ct) =>
        {
            // Touch the two balances in index order, so two transfers in opposite directions never wait on each other.
            var fromFirst = new SqlGuid(fromWarehouseId).CompareTo(new SqlGuid(toWarehouseId)) < 0;
            if (fromFirst && !await TryTakeAsync(fromWarehouseId, itemId, quantity, ct))
            {
                return new StockResult.Shortage(await CurrentAsync(fromWarehouseId, itemId, ct));
            }

            await AddAsync(toWarehouseId, itemId, quantity, ct);

            if (!fromFirst && !await TryTakeAsync(fromWarehouseId, itemId, quantity, ct))
            {
                return new StockResult.Shortage(await CurrentAsync(fromWarehouseId, itemId, ct));
            }

            Record(operation, fromWarehouseId, itemId, -quantity, MovementType.Transfer, reference);
            Record(operation, toWarehouseId, itemId, quantity, MovementType.Transfer, reference);
            return null;
        }, ct);
    }

    /// <summary>
    /// After a stock count. <paramref name="seen"/> is the balance the user saw when counting; if a sale or
    /// receipt happened since, the count is refused rather than silently undoing it.
    /// </summary>
    public Task<StockResult> AdjustAsync(Guid warehouseId, Guid itemId, decimal counted, decimal seen, string reason, CancellationToken ct)
    {
        if (counted == seen)
        {
            return Task.FromResult<StockResult>(new StockResult.NoChange());
        }

        return RunAsync([warehouseId], itemId, async (operation, ct) =>
        {
            if (!await TrySetAsync(warehouseId, itemId, counted, seen, ct))
            {
                return new StockResult.BalanceChanged(await CurrentAsync(warehouseId, itemId, ct));
            }

            Record(operation, warehouseId, itemId, counted - seen, MovementType.Adjustment, reason);
            return null;
        }, ct);
    }

    private async Task<StockResult> RunAsync(
        Guid[] warehouseIds, Guid itemId, Func<Guid, CancellationToken, Task<StockResult?>> change, CancellationToken ct)
    {
        if (await CheckAsync(warehouseIds, itemId, ct) is { } refused)
        {
            return refused;
        }

        for (var attempt = 1; ; attempt++)
        {
            var operation = Guid.CreateVersion7();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                if (await change(operation, ct) is { } failed)
                {
                    // Leaving without commit rolls back anything the operation already changed.
                    db.ChangeTracker.Clear();
                    return failed;
                }

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new StockResult.Done(operation, await BalancesAsync(warehouseIds, itemId, ct));
            }
            catch (Exception e) when (attempt < Attempts && IsDeadlock(e))
            {
                // Should not happen with the lock order above; retried rather than shown to the user if it does.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<StockResult?> CheckAsync(Guid[] warehouseIds, Guid itemId, CancellationToken ct)
    {
        // Read through the company filter: another company's id looks the same as one that does not exist.
        var warehouses = await db.Warehouses.AsNoTracking()
            .Where(w => warehouseIds.Contains(w.Id))
            .Select(w => w.IsActive)
            .ToListAsync(ct);
        var item = await db.Items.AsNoTracking().Where(i => i.Id == itemId).Select(i => (bool?)i.IsActive).SingleOrDefaultAsync(ct);

        if (warehouses.Count != warehouseIds.Distinct().Count() || item is null)
        {
            return new StockResult.NotFound();
        }

        return warehouses.All(active => active) && item.Value ? null : new StockResult.Inactive();
    }

    internal void Record(Guid operation, Guid warehouseId, Guid itemId, decimal quantity, MovementType type, string? reference) =>
        db.StockMovements.Add(StockMovement.Record(operation, warehouseId, itemId, quantity, type, reference, tenant.UserId, time.GetUtcNow()));

    internal Task<int> AddAsync(Guid warehouseId, Guid itemId, decimal quantity, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        // UPDLOCK + SERIALIZABLE holds the key range, so two first receipts of an item cannot both insert.
        return db.Database.ExecuteSqlAsync($"""
            UPDATE StockBalances WITH (UPDLOCK, SERIALIZABLE) SET Quantity = Quantity + {quantity}
            WHERE TenantId = {tenantId} AND WarehouseId = {warehouseId} AND ItemId = {itemId};
            IF @@ROWCOUNT = 0
                INSERT INTO StockBalances (WarehouseId, ItemId, TenantId, Quantity) VALUES ({warehouseId}, {itemId}, {tenantId}, {quantity});
            """, ct);
    }

    internal async Task<bool> TryTakeAsync(Guid warehouseId, Guid itemId, decimal quantity, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var rows = await db.Database.ExecuteSqlAsync($"""
            UPDATE StockBalances SET Quantity = Quantity - {quantity}
            WHERE TenantId = {tenantId} AND WarehouseId = {warehouseId} AND ItemId = {itemId} AND Quantity >= {quantity}
            """, ct);
        return rows == 1;
    }

    private async Task<bool> TrySetAsync(Guid warehouseId, Guid itemId, decimal counted, decimal seen, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var rows = await db.Database.ExecuteSqlAsync($"""
            UPDATE StockBalances SET Quantity = {counted}
            WHERE TenantId = {tenantId} AND WarehouseId = {warehouseId} AND ItemId = {itemId} AND Quantity = {seen}
            """, ct);
        if (rows == 1 || seen != 0)
        {
            return rows == 1;
        }

        // Counting an item that was never received here: there is no row yet, which is the same as a balance of 0.
        rows = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO StockBalances (WarehouseId, ItemId, TenantId, Quantity)
            SELECT {warehouseId}, {itemId}, {tenantId}, {counted}
            WHERE NOT EXISTS (SELECT 1 FROM StockBalances WITH (UPDLOCK, SERIALIZABLE) WHERE WarehouseId = {warehouseId} AND ItemId = {itemId})
            """, ct);
        return rows == 1;
    }

    internal async Task<decimal> CurrentAsync(Guid warehouseId, Guid itemId, CancellationToken ct) =>
        await db.StockBalances.AsNoTracking()
            .Where(b => b.WarehouseId == warehouseId && b.ItemId == itemId)
            .Select(b => (decimal?)b.Quantity)
            .SingleOrDefaultAsync(ct) ?? 0m;

    private async Task<IReadOnlyList<BalanceDto>> BalancesAsync(Guid[] warehouseIds, Guid itemId, CancellationToken ct)
    {
        var found = await db.StockBalances.AsNoTracking()
            .Where(b => warehouseIds.Contains(b.WarehouseId) && b.ItemId == itemId)
            .ToDictionaryAsync(b => b.WarehouseId, b => b.Quantity, ct);
        return [.. warehouseIds.Select(w => new BalanceDto(w, itemId, found.GetValueOrDefault(w)))];
    }

    internal static bool IsDeadlock(Exception e) =>
        e is SqlException { Number: DeadlockVictim } || e.InnerException is SqlException { Number: DeadlockVictim };
}
