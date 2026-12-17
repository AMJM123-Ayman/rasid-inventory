using Rasid.Domain.Invoices;
using Rasid.Domain.Tenancy;
using Xunit;

namespace Rasid.UnitTests.Invoices;

public sealed class InvoiceTests
{
    private static readonly Guid Warehouse = Guid.CreateVersion7();
    private static readonly Guid User = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Totals_are_sums_of_the_rounded_lines()
    {
        var item = Guid.CreateVersion7();
        var invoice = Draft(new InvoiceLineInput(item, 1, 10), new InvoiceLineInput(item, 1, 10), new InvoiceLineInput(item, 1, 10));

        // Each line has 1.23 VAT. VAT on the total alone would be 30 * 14 / 114 = 3.68.
        Assert.Equal(30m, invoice.Total);
        Assert.Equal(3.69m, invoice.Vat);
        Assert.Equal(26.31m, invoice.Subtotal);
    }

    [Fact]
    public void Lines_of_the_same_item_are_taken_from_stock_together()
    {
        var oil = Guid.CreateVersion7();
        var filter = Guid.CreateVersion7();
        var invoice = Draft(new InvoiceLineInput(oil, 2, 950), new InvoiceLineInput(filter, 1, 180), new InvoiceLineInput(oil, 1.5m, 950));

        var byItem = invoice.QuantityByItem();

        Assert.Equal(3.5m, byItem[oil]);
        Assert.Equal(1m, byItem[filter]);
    }

    [Fact]
    public void Issue_numbers_the_invoice_and_fixes_todays_rate()
    {
        var invoice = Draft(new InvoiceLineInput(Guid.CreateVersion7(), 1, 115));

        invoice.Issue("INV-2026-0001", 15, User, Now);

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal("INV-2026-0001", invoice.Number);
        Assert.Equal(15m, invoice.VatRate);
        Assert.Equal(15m, invoice.Vat);
        Assert.Equal(Now, invoice.IssuedAtUtc);
    }

    [Fact]
    public void An_empty_draft_cannot_be_issued()
    {
        var invoice = Draft();

        Assert.Throws<InvalidOperationException>(() => invoice.Issue("INV-2026-0001", 14, User, Now));
        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
    }

    [Fact]
    public void An_issued_invoice_cannot_be_changed()
    {
        var invoice = Draft(new InvoiceLineInput(Guid.CreateVersion7(), 1, 10));
        invoice.Issue("INV-2026-0001", 14, User, Now);

        var error = Assert.Throws<InvoiceStateException>(() => invoice.ChangeDraft(null, Warehouse, [], 14));

        Assert.Equal(InvoiceStatus.Issued, error.Actual);
    }

    [Fact]
    public void Only_an_issued_invoice_can_be_cancelled_and_only_once()
    {
        var invoice = Draft(new InvoiceLineInput(Guid.CreateVersion7(), 1, 10));
        Assert.Throws<InvoiceStateException>(() => invoice.Cancel("wrong customer", User, Now));

        invoice.Issue("INV-2026-0001", 14, User, Now);
        invoice.Cancel("wrong customer", User, Now.AddHours(1));

        Assert.Equal(InvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal("INV-2026-0001", invoice.Number);
        Assert.Throws<InvoiceStateException>(() => invoice.Cancel("again", User, Now));
        Assert.Throws<InvoiceStateException>(() => invoice.Issue("INV-2026-0002", 14, User, Now));
    }

    [Fact]
    public void A_cancel_needs_a_reason()
    {
        var invoice = Draft(new InvoiceLineInput(Guid.CreateVersion7(), 1, 10));
        invoice.Issue("INV-2026-0001", 14, User, Now);

        Assert.Throws<ArgumentException>(() => invoice.Cancel("  ", User, Now));
    }

    [Fact]
    public void More_than_100_lines_are_refused()
    {
        var lines = Enumerable.Range(0, Invoice.MaxLines + 1).Select(_ => new InvoiceLineInput(Guid.CreateVersion7(), 1, 1)).ToArray();

        Assert.Throws<ArgumentException>(() => Draft(lines));
    }

    private static Invoice Draft(params InvoiceLineInput[] lines) =>
        Invoice.CreateDraft(null, Warehouse, lines, 14, User, Now);
}

public sealed class InvoiceNumberTests
{
    [Fact]
    public void Number_has_four_digits_at_least()
    {
        Assert.Equal("INV-2026-0007", InvoiceNumbers.Format(2026, 7));
        Assert.Equal("INV-2026-12345", InvoiceNumbers.Format(2026, 12345));
    }

    [Theory]
    [InlineData("Africa/Cairo", 2027)] // 00:30 on 1 January in Cairo
    [InlineData("Asia/Riyadh", 2027)] // 01:30 on 1 January in Riyadh
    [InlineData("UTC", 2026)]
    public void Year_is_the_companys_local_year(string timeZone, int year)
    {
        var lateOnNewYearsEveUtc = new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero);

        Assert.Equal(year, InvoiceNumbers.LocalYear(lateOnNewYearsEveUtc, timeZone));
    }
}

public sealed class LocalCalendarTests
{
    [Fact]
    public void Cairo_day_starts_at_22_utc_in_winter()
    {
        var (start, end) = LocalCalendar.DayUtc(new DateOnly(2026, 12, 1), "Africa/Cairo");

        Assert.Equal(new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 22, 0, 0, TimeSpan.Zero), end);
    }

    [Fact]
    public void Riyadh_today_turns_at_21_utc()
    {
        Assert.Equal(new DateOnly(2026, 12, 17), LocalCalendar.Today(new DateTimeOffset(2026, 12, 17, 20, 59, 0, TimeSpan.Zero), "Asia/Riyadh"));
        Assert.Equal(new DateOnly(2026, 12, 18), LocalCalendar.Today(new DateTimeOffset(2026, 12, 17, 21, 0, 0, TimeSpan.Zero), "Asia/Riyadh"));
    }

    [Fact]
    public void A_day_whose_midnight_is_skipped_still_has_a_start()
    {
        // Egypt moves the clock from 00:00 to 01:00 on the last Friday of April.
        var day = new DateOnly(2026, 4, 24);

        var (start, end) = LocalCalendar.DayUtc(day, "Africa/Cairo");

        Assert.Equal(new DateTimeOffset(2026, 4, 23, 22, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(TimeSpan.FromHours(23), end - start);
    }
}
