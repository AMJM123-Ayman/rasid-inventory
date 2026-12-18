using System.Globalization;
using System.Security.Claims;
using Rasid.Application.Stock;
using Rasid.Domain.Items;
using Rasid.Domain.Stock;
using Rasid.Domain.Tenancy;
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

    /// <summary>First letter for the round marks in the menu.</summary>
    public static string Initial(string? text) =>
        string.IsNullOrWhiteSpace(text) ? "?" : char.ToUpperInvariant(text.Trim()[0]).ToString();

    public static string RoleKey(Role role) => "Role" + role;

    public static string RoleKey(ClaimsPrincipal user) =>
        Enum.TryParse<Role>(user.FindFirst(HttpCurrentTenant.RoleClaim)?.Value, out var role) ? "Role" + role : "RoleOwner";

    /// <summary>Short currency mark in the page language. Falls back to the ISO code.</summary>
    public static string CurrencyKey(string? code) => code is "EGP" or "SAR" ? "Currency" + code : "CurrencyOther";

    public static string MoneyShort(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);

    public static string Percent(decimal part, decimal whole) =>
        whole <= 0 ? "0" : Math.Clamp(part / whole * 100m, 0m, 100m).ToString("0.#", CultureInfo.InvariantCulture);

    public static string InvoiceClass(Domain.Invoices.InvoiceStatus status) => status switch
    {
        Domain.Invoices.InvoiceStatus.Draft => "draft",
        Domain.Invoices.InvoiceStatus.Cancelled => "out",
        _ => "ok",
    };

    public static string MoveClass(MovementType type) => type.ToString().ToLowerInvariant();

    public static string MoveIcon(MovementType type) => type switch
    {
        MovementType.Receipt or MovementType.SaleReversal => "in",
        MovementType.Issue or MovementType.Sale => "out",
        MovementType.Transfer => "transfer",
        _ => "count",
    };

    public static string UnitKey(Unit unit) => "Unit" + unit;

    public static string AuditEntityKey(string entity) => "AuditEntity" + entity;

    public static string AuditActionKey(string action) => "AuditAction" + action;

    public static string MovementKey(MovementType type) => "Movement" + type;

    public static string StatusKey(StockStatus status) => "Status" + status;

    public static string StatusClass(StockStatus status) => status switch
    {
        StockStatus.Out => "out",
        StockStatus.Low => "low",
        _ => "ok",
    };

    /// <summary>Today's date in the company's time zone, in the page language ("الخميس 17 ديسمبر").</summary>
    public static string Today(string? timeZone, TimeProvider clock) =>
        Local(clock.GetUtcNow(), timeZone).ToString("dddd d MMMM", CultureInfo.CurrentCulture);

    private static DateTimeOffset Local(DateTimeOffset utc, string? timeZone) =>
        timeZone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone) ? TimeZoneInfo.ConvertTime(utc, zone) : utc;

    /// <summary>One ring segment of the status chart: dash length and where it starts, as SVG wants them.</summary>
    public static (string Dash, string Offset) Ring(int count, int before, int total, double circumference)
    {
        if (total == 0 || count == 0)
        {
            return ("0 " + circumference.ToString("0.##", CultureInfo.InvariantCulture), "0");
        }

        // A small gap between segments, unless one segment is the whole ring.
        var gap = count == total ? 0 : 3;
        var length = Math.Max(circumference * count / total - gap, 1);
        var start = circumference * before / total;
        return (
            $"{length.ToString("0.##", CultureInfo.InvariantCulture)} {(circumference - length).ToString("0.##", CultureInfo.InvariantCulture)}",
            (-start).ToString("0.##", CultureInfo.InvariantCulture));
    }

    public static string Time(DateTimeOffset utc, string? timeZone)
    {
        return Local(utc, timeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
