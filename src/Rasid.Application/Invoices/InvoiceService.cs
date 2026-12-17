using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Common;
using Rasid.Application.Items;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;

namespace Rasid.Application.Invoices;

public sealed record InvoiceLineDto(
    int LineNo, Guid ItemId, string Sku, string NameAr, string? NameEn, Unit Unit, decimal Quantity, decimal UnitPrice, decimal LineTotal, decimal Vat, decimal Net);

public sealed record InvoiceDto(
    Guid Id,
    string? Number,
    InvoiceStatus Status,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerTaxNumber,
    Guid WarehouseId,
    string WarehouseName,
    decimal VatRate,
    decimal Subtotal,
    decimal Vat,
    decimal Total,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? IssuedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancelReason,
    string Version,
    IReadOnlyList<InvoiceLineDto> Lines);

public sealed record InvoiceRow(
    Guid Id, string? Number, InvoiceStatus Status, string? CustomerName, string WarehouseName, int LineCount, decimal Total, DateTimeOffset CreatedAtUtc, DateTimeOffset? IssuedAtUtc);

public sealed record InvoiceCounts(int Draft, int Issued, int Cancelled)
{
    public int All => Draft + Issued + Cancelled;
}

public sealed record InvoicePage(PagedResult<InvoiceRow> Rows, InvoiceCounts Counts);

public sealed record CompanyHeader(string Name, string Language, string Currency, string TimeZone);

public sealed record PickItem(Guid Id, string Sku, string NameAr, string? NameEn, decimal SalePrice);

public sealed record InvoicePickLists(
    IReadOnlyList<(Guid Id, string Name, string? Phone)> Customers,
    IReadOnlyList<(Guid Id, string Code, string Name)> Warehouses,
    IReadOnlyList<PickItem> Items);

public sealed record DraftInput(Guid? CustomerId, Guid WarehouseId, IReadOnlyList<InvoiceLineInput> Lines);

public abstract record DraftResult
{
    public sealed record Saved(InvoiceDto Invoice) : DraftResult;

    public sealed record Deleted : DraftResult;

    public sealed record NotFound : DraftResult;

    public sealed record Stale : DraftResult;

    /// <summary>Only drafts are edited or deleted.</summary>
    public sealed record NotDraft(InvoiceStatus Status) : DraftResult;

    /// <summary>The customer, warehouse or an item does not exist in this company, or is inactive. Field names the input.</summary>
    public sealed record Invalid(string Field, int? LineNo = null) : DraftResult;
}

/// <summary>Drafts and reading. Issuing and cancelling touch stock and live in InvoicePosting.</summary>
public sealed class InvoiceService(IRasidDb db, ICurrentTenant tenant, TimeProvider time)
{
    public async Task<InvoicePage> ListAsync(InvoiceStatus? status, string? search, PageRequest page, CancellationToken ct)
    {
        var query = db.Invoices.AsNoTracking();
        if (ItemService.Normalize(search) is { } q)
        {
            // Matches the number or the customer's name or phone.
            query = query.Where(i => (i.Number != null && i.Number.Contains(q))
                || db.Customers.Any(c => c.Id == i.CustomerId && (c.Name.Contains(q) || (c.Phone != null && c.Phone.Contains(q)))));
        }

        var counts = await query.GroupBy(i => i.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Count(InvoiceStatus s) => counts.SingleOrDefault(c => c.Key == s)?.Count ?? 0;

        if (status is { } wanted)
        {
            query = query.Where(i => i.Status == wanted);
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(i => i.CreatedAtUtc).ThenByDescending(i => i.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(i => new InvoiceRow(
                i.Id,
                i.Number,
                i.Status,
                db.Customers.Where(c => c.Id == i.CustomerId).Select(c => c.Name).FirstOrDefault(),
                db.Warehouses.Where(w => w.Id == i.WarehouseId).Select(w => w.Name).First(),
                i.Lines.Count,
                i.Total,
                i.CreatedAtUtc,
                i.IssuedAtUtc))
            .ToListAsync(ct);

        return new InvoicePage(
            new PagedResult<InvoiceRow>(rows, total, page.Page, page.PageSize),
            new InvoiceCounts(Count(InvoiceStatus.Draft), Count(InvoiceStatus.Issued), Count(InvoiceStatus.Cancelled)));
    }

    public async Task<InvoiceDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var invoice = await db.Invoices.AsNoTracking().Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == id, ct);
        return invoice is null ? null : await ToDtoAsync(invoice, ct);
    }

    public async Task<DraftResult> CreateAsync(DraftInput input, CancellationToken ct)
    {
        if (await CheckAsync(input, ct) is { } invalid)
        {
            return invalid;
        }

        var invoice = Invoice.CreateDraft(input.CustomerId, input.WarehouseId, input.Lines, await RateAsync(ct), tenant.UserId, time.GetUtcNow());
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);
        return new DraftResult.Saved(await ToDtoAsync(invoice, ct));
    }

    public async Task<DraftResult> UpdateAsync(Guid id, DraftInput input, byte[] version, CancellationToken ct)
    {
        var invoice = await db.Invoices.Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null)
        {
            return new DraftResult.NotFound();
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            return new DraftResult.NotDraft(invoice.Status);
        }

        if (!invoice.Version.AsSpan().SequenceEqual(version))
        {
            return new DraftResult.Stale();
        }

        if (await CheckAsync(input, ct) is { } invalid)
        {
            return invalid;
        }

        invoice.ChangeDraft(input.CustomerId, input.WarehouseId, input.Lines, await RateAsync(ct));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DraftResult.Stale();
        }

        return new DraftResult.Saved(await ToDtoAsync(invoice, ct));
    }

    /// <summary>Drafts are deleted for real: they never took stock or used a number.</summary>
    public async Task<DraftResult> DeleteAsync(Guid id, CancellationToken ct)
    {
        var invoice = await db.Invoices.Include(i => i.Lines).SingleOrDefaultAsync(i => i.Id == id, ct);
        if (invoice is null)
        {
            return new DraftResult.NotFound();
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            return new DraftResult.NotDraft(invoice.Status);
        }

        db.Invoices.Remove(invoice);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new DraftResult.Stale();
        }

        return new DraftResult.Deleted();
    }

    /// <summary>Active customers, warehouses and items for the invoice form. Loads every active row (known issue 12).</summary>
    public async Task<InvoicePickLists> PickListsAsync(CancellationToken ct)
    {
        var customers = await db.Customers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.Phone }).ToListAsync(ct);
        var warehouses = await db.Warehouses.AsNoTracking().Where(w => w.IsActive).OrderBy(w => w.Code)
            .Select(w => new { w.Id, w.Code, w.Name }).ToListAsync(ct);
        var items = await db.Items.AsNoTracking().Where(i => i.IsActive).OrderBy(i => i.Sku)
            .Select(i => new PickItem(i.Id, i.Sku, i.NameAr, i.NameEn, i.SalePrice)).ToListAsync(ct);
        return new InvoicePickLists(
            [.. customers.Select(c => (c.Id, c.Name, c.Phone))],
            [.. warehouses.Select(w => (w.Id, w.Code, w.Name))],
            items);
    }

    /// <summary>What the printed invoice needs about the company itself.</summary>
    public Task<CompanyHeader> CompanyAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        return db.Tenants.AsNoTracking().Where(t => t.Id == tenantId)
            .Select(t => new CompanyHeader(t.Name, t.DefaultLanguage, t.Currency, t.TimeZone)).SingleAsync(ct);
    }

    private Task<decimal> RateAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        return db.Tenants.Where(t => t.Id == tenantId).Select(t => t.VatRate).SingleAsync(ct);
    }

    private async Task<DraftResult.Invalid?> CheckAsync(DraftInput input, CancellationToken ct)
    {
        // Every lookup goes through the company filter, so another company's id is "not found" like a wrong one.
        if (input.CustomerId is { } customerId && !await db.Customers.AnyAsync(c => c.Id == customerId && c.IsActive, ct))
        {
            return new DraftResult.Invalid(nameof(input.CustomerId));
        }

        if (!await db.Warehouses.AnyAsync(w => w.Id == input.WarehouseId && w.IsActive, ct))
        {
            return new DraftResult.Invalid(nameof(input.WarehouseId));
        }

        var itemIds = input.Lines.Select(l => l.ItemId).Distinct().ToList();
        var active = await db.Items.Where(i => itemIds.Contains(i.Id) && i.IsActive).Select(i => i.Id).ToListAsync(ct);
        for (var i = 0; i < input.Lines.Count; i++)
        {
            if (!active.Contains(input.Lines[i].ItemId))
            {
                return new DraftResult.Invalid("ItemId", i + 1);
            }
        }

        return null;
    }

    private async Task<InvoiceDto> ToDtoAsync(Invoice invoice, CancellationToken ct)
    {
        var customer = invoice.CustomerId is { } customerId
            ? await db.Customers.AsNoTracking().Where(c => c.Id == customerId).Select(c => new { c.Name, c.Phone, c.TaxNumber }).SingleOrDefaultAsync(ct)
            : null;
        var warehouse = await db.Warehouses.AsNoTracking().Where(w => w.Id == invoice.WarehouseId).Select(w => w.Name).SingleAsync(ct);
        var itemIds = invoice.Lines.Select(l => l.ItemId).Distinct().ToList();
        var items = await db.Items.AsNoTracking()
            .Where(i => itemIds.Contains(i.Id))
            .Select(i => new { i.Id, i.Sku, i.NameAr, i.NameEn, i.Unit })
            .ToDictionaryAsync(i => i.Id, ct);

        var lines = invoice.Lines.OrderBy(l => l.LineNo).Select(l =>
        {
            var item = items[l.ItemId];
            return new InvoiceLineDto(l.LineNo, l.ItemId, item.Sku, item.NameAr, item.NameEn, item.Unit, l.Quantity, l.UnitPrice, l.LineTotal, l.Vat, l.Net);
        }).ToList();

        return new InvoiceDto(
            invoice.Id, invoice.Number, invoice.Status, invoice.CustomerId, customer?.Name, customer?.Phone, customer?.TaxNumber,
            invoice.WarehouseId, warehouse, invoice.VatRate, invoice.Subtotal, invoice.Vat, invoice.Total,
            invoice.CreatedAtUtc, invoice.IssuedAtUtc, invoice.CancelledAtUtc, invoice.CancelReason,
            Convert.ToBase64String(invoice.Version), lines);
    }
}
