using Rasid.Domain.Tenancy;

namespace Rasid.Domain.Reports;

/// <summary>
/// One company's figures for one finished local day, written once by the nightly job and never edited.
/// A sale cancelled after the row was written stays in it: the row is what the day looked like at its end.
/// </summary>
public sealed class DailySummary : ITenantOwned
{
    private DailySummary()
    {
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public DateOnly Day { get; private set; }

    public decimal SalesTotal { get; private set; }

    public int InvoiceCount { get; private set; }

    /// <summary>Balances at or below their minimum when the row was written; there is no history of balances to look back at.</summary>
    public int LowStockCount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static DailySummary Create(DateOnly day, decimal salesTotal, int invoiceCount, int lowStockCount, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(salesTotal);
        ArgumentOutOfRangeException.ThrowIfNegative(invoiceCount);
        ArgumentOutOfRangeException.ThrowIfNegative(lowStockCount);
        return new DailySummary
        {
            Id = Guid.CreateVersion7(),
            Day = day,
            SalesTotal = salesTotal,
            InvoiceCount = invoiceCount,
            LowStockCount = lowStockCount,
            CreatedAtUtc = now,
        };
    }
}
