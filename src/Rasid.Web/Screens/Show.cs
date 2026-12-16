using System.Globalization;
using Rasid.Application.Stock;
using Rasid.Domain.Items;
using Rasid.Domain.Stock;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

/// <summary>How values look on screen. Western digits in both languages (see DESIGN.md).</summary>
public static class Show
{
    private static bool English => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Localization.English;

    /// <summary>English screens fall back to the Arabic name when an item has no English one.</summary>
    public static string ItemName(string nameAr, string? nameEn) => English && !string.IsNullOrEmpty(nameEn) ? nameEn : nameAr;

    public static string Quantity(decimal value) => value.ToString("#,0.###", CultureInfo.InvariantCulture);

    public static string Money(decimal value) => value.ToString("#,0.00", CultureInfo.InvariantCulture);

    /// <summary>Plain numbers for input boxes: no thousands separators, so they bind back unchanged.</summary>
    public static string Input(decimal? value) => value?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";

    public static string UnitKey(Unit unit) => "Unit" + unit;

    public static string MovementKey(MovementType type) => "Movement" + type;

    public static string StatusKey(StockStatus status) => "Status" + status;

    public static string StatusClass(StockStatus status) => status switch
    {
        StockStatus.Out => "out",
        StockStatus.Low => "low",
        _ => "ok",
    };

    public static string Time(DateTimeOffset utc, string? timeZone)
    {
        var local = timeZone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone)
            ? TimeZoneInfo.ConvertTime(utc, zone)
            : utc;
        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
