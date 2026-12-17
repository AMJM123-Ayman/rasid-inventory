namespace Rasid.Domain.Tenancy;

/// <summary>
/// Days in the company's own time zone (PROJECT_PLAN 7.5). "Today" for a shop in Riyadh starts at
/// midnight in Riyadh, not in UTC. An unknown zone falls back to UTC instead of failing the page.
/// </summary>
public static class LocalCalendar
{
    public static DateOnly Today(DateTimeOffset utcNow, string timeZone) =>
        DateOnly.FromDateTime(ToLocal(utcNow, timeZone).DateTime);

    public static int Year(DateTimeOffset utc, string timeZone) => ToLocal(utc, timeZone).Year;

    /// <summary>The UTC instant the local day starts.</summary>
    public static DateTimeOffset StartUtc(DateOnly day, string timeZone)
    {
        var zone = Find(timeZone);
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        // Egypt moves its clocks forward at midnight, so on that day 00:00 never happens and the day starts at 01:00.
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    /// <summary>[start, end) of the local day in UTC.</summary>
    public static (DateTimeOffset Start, DateTimeOffset End) DayUtc(DateOnly day, string timeZone) =>
        (StartUtc(day, timeZone), StartUtc(day.AddDays(1), timeZone));

    private static DateTimeOffset ToLocal(DateTimeOffset utc, string timeZone) => TimeZoneInfo.ConvertTime(utc, Find(timeZone));

    private static TimeZoneInfo Find(string timeZone) =>
        TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) ? zone : TimeZoneInfo.Utc;
}
