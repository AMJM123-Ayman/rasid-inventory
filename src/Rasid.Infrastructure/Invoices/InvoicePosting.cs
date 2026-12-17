using System.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Domain.Invoices;
using Rasid.Domain.Stock;
using Rasid.Infrastructure.Persistence;
using Rasid.Infrastructure.Stock;

namespace Rasid.Infrastructure.Invoices;

public abstract record PostResult
{
    public sealed record Done : PostResult;

    public sealed record NotFound : PostResult;

    public sealed record Stale : PostResult;

    public sealed record WrongStatus(InvoiceStatus Status) : PostResult;

    public sealed record Empty : PostResult;

    public sealed record InactiveWarehouse : PostResult;

    /// <summary>The first line of an item that is short, and how much the warehouse has. Nothing was saved.</summary>
    public sealed record Shortage(int LineNo, decimal Available) : PostResult;
}

/// <summary>
/// Issuing and cancelling: the invoice, its stock movements, the balances and the number change in one
/// transaction, so a sale is either complete or did not happen.
/// </summary>
public sealed class InvoicePosting(RasidDbContext db, ICurrentTenant tenant, TimeProvider time, StockService stock)
{
    private const string InvoiceDocType = InvoiceNumbers.Prefix;
    private const int Attempts = 3;

    public Task<PostResult> IssueAsync(Guid invoiceId, byte[]? version, CancellationToken ct) =>
        RunAsync(invoiceId, version, InvoiceStatus.Draft, async (invoice, operation, now, ct) =>
        {
            if (invoice.Lines.Count == 0)
            {
                return new PostResult.Empty();
            }

            if (!await db.Warehouses.AnyAsync(w => w.Id == invoice.WarehouseId && w.IsActive, ct))
            {
                return new PostResult.InactiveWarehouse();
            }

            foreach (var (itemId, quantity) in InLockOrder(invoice))
            {
                if (!await stock.TryTakeAsync(invoice.WarehouseId, itemId, quantity, ct))
                {
                    var lineNo = invoice.Lines.Where(l => l.ItemId == itemId).Min(l => l.LineNo);
                    return new PostResult.Shortage(lineNo, await stock.CurrentAsync(invoice.WarehouseId, itemId, ct));
                }
            }

            var company = await db.Tenants.AsNoTracking()
                .Where(t => t.Id == tenant.TenantId)
                .Select(t => new { t.VatRate, t.TimeZone })
                .SingleAsync(ct);

            // The counter is taken last, so the time other issues of this company wait on it stays short.
            var year = InvoiceNumbers.LocalYear(now, company.TimeZone);
            var number = InvoiceNumbers.Format(year, await NextNumberAsync(year, ct));

            invoice.Issue(number, company.VatRate, tenant.UserId, now);
            foreach (var (itemId, quantity) in InLockOrder(invoice))
            {
                stock.Record(operation, invoice.WarehouseId, itemId, -quantity, MovementType.Sale, number);
            }

            return null;
        }, ct);

    public Task<PostResult> CancelAsync(Guid invoiceId, string reason, byte[]? version, CancellationToken ct) =>
        RunAsync(invoiceId, version, InvoiceStatus.Issued, async (invoice, operation, now, ct) =>
        {
            // The stock goes back today; the sale stays on its own day (PROJECT_PLAN 7.4).
            invoice.Cancel(reason, tenant.UserId, now);
            foreach (var (itemId, quantity) in InLockOrder(invoice))
            {
                await stock.AddAsync(invoice.WarehouseId, itemId, quantity, ct);
                stock.Record(operation, invoice.WarehouseId, itemId, quantity, MovementType.SaleReversal, invoice.Number);
            }

            return null;
        }, ct);

    private async Task<PostResult> RunAsync(
        Guid invoiceId,
        byte[]? version,
        InvoiceStatus expected,
        Func<Invoice, Guid, DateTimeOffset, CancellationToken, Task<PostResult?>> change,
        CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            stock.ForgetTaken();
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var invoice = await db.Invoices.Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == invoiceId, ct);
                if (invoice is null)
                {
                    return new PostResult.NotFound();
                }

                if (version is not null && !invoice.Version.AsSpan().SequenceEqual(version))
                {
                    db.ChangeTracker.Clear();
                    return new PostResult.Stale();
                }

                if (invoice.Status != expected)
                {
                    db.ChangeTracker.Clear();
                    return new PostResult.WrongStatus(invoice.Status);
                }

                if (await change(invoice, Guid.CreateVersion7(), time.GetUtcNow(), ct) is { } failed)
                {
                    // Leaving without commit rolls back the balances already taken.
                    db.ChangeTracker.Clear();
                    return failed;
                }

                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                await stock.AlertAsync(ct);
                return new PostResult.Done();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone issued, cancelled or edited the same invoice a moment earlier. Their change stands.
                db.ChangeTracker.Clear();
                return new PostResult.Stale();
            }
            catch (Exception e) when (attempt < Attempts && StockService.IsDeadlock(e))
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>One entry per item in index order, the same order every sale and transfer uses, so they never deadlock.</summary>
    private static IEnumerable<(Guid ItemId, decimal Quantity)> InLockOrder(Invoice invoice) =>
        invoice.QuantityByItem()
            .OrderBy(p => new SqlGuid(p.Key))
            .Select(p => (p.Key, p.Value));

    private async Task<int> NextNumberAsync(int year, CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        // UPDLOCK + SERIALIZABLE: the row (or the gap where it will be) stays locked until commit, so a parallel
        // issue waits here and then gets the next number. A rolled-back issue gives its number back (ADR 0006).
        await db.Database.ExecuteSqlAsync($"""
            UPDATE DocumentCounters WITH (UPDLOCK, SERIALIZABLE) SET LastNumber = LastNumber + 1
            WHERE TenantId = {tenantId} AND DocType = {InvoiceDocType} AND Year = {year};
            IF @@ROWCOUNT = 0
                INSERT INTO DocumentCounters (TenantId, DocType, Year, LastNumber) VALUES ({tenantId}, {InvoiceDocType}, {year}, 1);
            """, ct);

        return await db.DocumentCounters
            .Where(c => c.TenantId == tenantId && c.DocType == InvoiceDocType && c.Year == year)
            .Select(c => c.LastNumber)
            .SingleAsync(ct);
    }
}
