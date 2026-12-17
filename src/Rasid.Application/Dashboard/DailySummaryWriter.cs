using Microsoft.EntityFrameworkCore;
using Rasid.Application.Abstractions;
using Rasid.Application.Stock;
using Rasid.Domain.Reports;
using Rasid.Domain.Tenancy;

namespace Rasid.Application.Dashboard;

/// <summary>Writes the current company's missing rows for finished days (Plan 5).</summary>
public sealed class DailySummaryWriter(IRasidDb db, ICurrentTenant tenant, DashboardService dashboard, StockQueries stock, TimeProvider time)
{
    /// <summary>How far back a missed night is caught up: the chart never shows older days.</summary>
    public const int CatchUpDays = DashboardService.ChartDays;

    public async Task<int> WriteMissingAsync(CancellationToken ct)
    {
        var tenantId = tenant.TenantId;
        var timeZone = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.TimeZone).SingleAsync(ct);
        var now = time.GetUtcNow();
        var today = LocalCalendar.Today(now, timeZone);

        // Nothing happened before the first stock movement (an invoice needs stock), so there is nothing to sum.
        var firstMovement = await db.StockMovements.AsNoTracking().MinAsync(m => (DateTimeOffset?)m.CreatedAtUtc, ct);
        if (firstMovement is null)
        {
            return 0;
        }

        var from = LocalCalendar.Today(firstMovement.Value, timeZone);
        if (from < today.AddDays(-CatchUpDays))
        {
            from = today.AddDays(-CatchUpDays);
        }

        var existing = await db.DailySummaries.AsNoTracking().Where(s => s.Day >= from).Select(s => s.Day).ToListAsync(ct);
        var (_, lowStock) = await stock.NeedsReorderAsync(0, ct);
        var written = 0;
        for (var day = from; day < today; day = day.AddDays(1))
        {
            if (existing.Contains(day))
            {
                continue;
            }

            var (start, end) = LocalCalendar.DayUtc(day, timeZone);
            var (total, count) = await dashboard.SoldBetweenAsync(start, end, ct);
            db.DailySummaries.Add(DailySummary.Create(day, total, count, lowStock, now));
            written++;
        }

        if (written > 0)
        {
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (UniqueConstraintException)
            {
                // Another copy of the job wrote these days first; its rows are as good as ours.
                return 0;
            }
        }

        return written;
    }
}
