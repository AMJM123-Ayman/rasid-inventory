using System.Globalization;

namespace Rasid.Domain.Invoices;

public static class InvoiceNumbers
{
    public const string Prefix = "INV";

    public static string Format(int year, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}-{year}-{sequence:0000}");

    /// <summary>
    /// The company's local year at that moment (PROJECT_PLAN 7.5): an invoice issued at 00:30 on 1 January
    /// in Cairo is a new-year invoice even though it is still 31 December in UTC.
    /// </summary>
    public static int LocalYear(DateTimeOffset utc, string timeZone) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) ? TimeZoneInfo.ConvertTime(utc, zone).Year : utc.UtcDateTime.Year;
}
