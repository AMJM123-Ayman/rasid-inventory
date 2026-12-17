using System.Security.Claims;
using Rasid.Application.Security;
using Rasid.Domain.Tenancy;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

public static class ScreenUser
{
    public const string EmailClaim = "email";
    public const string CompanyClaim = "company";
    public const string TimeZoneClaim = "tz";
    public const string CurrencyClaim = "cur";

    /// <summary>Only for showing or hiding buttons. The controller action still checks the permission.</summary>
    public static bool Can(this ClaimsPrincipal user, Permission permission) =>
        Enum.TryParse<Role>(user.FindFirst(HttpCurrentTenant.RoleClaim)?.Value, out var role)
        && RolePermissions.For(role).Contains(permission);

    public static string? Email(this ClaimsPrincipal user) => user.FindFirst(EmailClaim)?.Value;

    public static string? Company(this ClaimsPrincipal user) => user.FindFirst(CompanyClaim)?.Value;

    public static string? TimeZone(this ClaimsPrincipal user) => user.FindFirst(TimeZoneClaim)?.Value;

    public static string? Currency(this ClaimsPrincipal user) => user.FindFirst(CurrencyClaim)?.Value;
}
