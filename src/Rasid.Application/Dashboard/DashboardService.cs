using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Stock;
using Rasid.Domain.Invoices;
using Rasid.Domain.Items;
using Rasid.Domain.Reports;
using Rasid.Domain.Tenancy;

namespace Rasid.Application.Dashboard;

public sealed record DaySales(DateOnly Day, decimal Total, int Invoices);

public sealed record TopItem(Guid ItemId, string Sku, string NameAr, string? NameEn, Unit Unit, decimal Quantity, decimal Total);

public sealed record SalesSummary(
    decimal Today,
    int TodayInvoices,
    decimal Month,
    int MonthInvoices,
    IReadOnlyList<TopItem> TopItems,
    IReadOnlyList<DaySales> LastDays);

public sealed record LowStockSummary(IReadOnlyList<StockRow> Rows, int Total);

/// <summary>Sales is null for a role that may not see sales (the storekeeper).</summary>
public sealed record DashboardView(DateOnly Today, string Currency, SalesSummary? Sales, LowStockSummary LowStock);

public sealed class DashboardService(IRasidDb db, ICurrentTenant tenant, StockQueries stock, TimeProvider time)
{
    public const int ChartDays = 14;
    public const int TopCount = 5;
    public const int LowStockListSize = 8;

    public async Task<DashboardView> GetAsync(bool withSales, CancellationToken ct)
    {
        var company = await CompanyAsync(ct);
        var today = LocalCalendar.Today(time.GetUtcNow(), company.TimeZone);
        var (rows, total) = await stock.NeedsReorderAsync(LowStockListSize, ct);
        var sales = withSales ? await SalesAsync(today, company.TimeZone, ct) : null;
        return new DashboardView(today, company.Currency, sales, new LowStockSummary(rows, total));
    }

    /// <summary>Issued invoices in [start, end). Cancelled ones are not sales.</summary>
    public async Task<(decimal Total, int Count)> SoldBetweenAsync(DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        var totals = await Issued(start, end)
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Sum(i => i.Total), Count = g.Count() })
            .SingleOrDefaultAsync(ct);
        return totals is null ? (0m, 0) : (totals.Total, totals.Count);
    }

    private async Task<SalesSummary> SalesAsync(DateOnly today, string timeZone, CancellationToken ct)
    {
        var (dayStart, dayEnd) = LocalCalendar.DayUtc(today, timeZone);
        var monthStart = LocalCalendar.StartUtc(new DateOnly(today.Year, today.Month, 1), timeZone);
        var (todayTotal, todayCount) = await SoldBetweenAsync(dayStart, dayEnd, ct);
        var (monthTotal, monthCount) = await SoldBetweenAsync(monthStart, dayEnd, ct);

        var sold =
            from invoice in Issued(monthStart, dayEnd)
            from line in invoice.Lines
            group line by line.ItemId into g
            select new { ItemId = g.Key, Quantity = g.Sum(l => l.Quantity), Total = g.Sum(l => l.LineTotal) };
        var top = await (
                from x in sold
                join item in db.Items.AsNoTracking() on x.ItemId equals item.Id
                orderby x.Quantity descending, x.Total descending, item.Sku
                select new { x.ItemId, item.Sku, item.NameAr, item.NameEn, item.Unit, x.Quantity, x.Total })
            .Take(TopCount)
            .ToListAsync(ct);

        return new SalesSummary(
            todayTotal,
            todayCount,
            monthTotal,
            monthCount,
            [.. top.Select(t => new TopItem(t.ItemId, t.Sku, t.NameAr, t.NameEn, t.Unit, t.Quantity, t.Total))],
            await LastDaysAsync(today, timeZone, todayTotal, todayCount, ct));
    }

    /// <summary>
    /// The finished days come from the nightly rows. A day with no row yet (a new company, or the job has not
    /// caught up) is counted from the invoices, so the chart is never missing a bar. Today is always live.
    /// </summary>
    private async Task<IReadOnlyList<DaySales>> LastDaysAsync(DateOnly today, string timeZone, decimal todayTotal, int todayCount, CancellationToken ct)
    {
        var first = today.AddDays(-(ChartDays - 1));
        var stored = await db.DailySummaries.AsNoTracking()
            .Where(s => s.Day >= first && s.Day < today)
            .ToDictionaryAsync(s => s.Day, ct);

        // Days without a row are counted from the invoices, in one query for the whole range.
        var sold = new Dictionary<DateOnly, (decimal Total, int Count)>();
        if (stored.Count < ChartDays - 1)
        {
            var issued = await Issued(LocalCalendar.StartUtc(first, timeZone), LocalCalendar.StartUtc(today, timeZone))
                .Select(i => new { i.IssuedAtUtc, i.Total })
                .ToListAsync(ct);
            foreach (var invoice in issued)
            {
                var day = LocalCalendar.Today(invoice.IssuedAtUtc!.Value, timeZone);
                var (total, count) = sold.GetValueOrDefault(day);
                sold[day] = (total + invoice.Total, count + 1);
            }
        }

        var days = new List<DaySales>(ChartDays);
        for (var day = first; day < today; day = day.AddDays(1))
        {
            if (stored.TryGetValue(day, out var row))
            {
                days.Add(new DaySales(day, row.SalesTotal, row.InvoiceCount));
            }
            else
            {
                var (total, count) = sold.GetValueOrDefault(day);
                days.Add(new DaySales(day, total, count));
            }
        }

        days.Add(new DaySales(today, todayTotal, todayCount));
        return days;
    }

    private IQueryable<Invoice> Issued(DateTimeOffset start, DateTimeOffset end) =>
        db.Invoices.AsNoTracking().Where(i => i.Status == InvoiceStatus.Issued && i.IssuedAtUtc >= start && i.IssuedAtUtc < end);

    private Task<CompanyRow> CompanyAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        return db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => new CompanyRow(t.TimeZone, t.Currency)).SingleAsync(ct);
    }

    private sealed record CompanyRow(string TimeZone, string Currency);
}
