using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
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

    /// <summary>What the screens' cookie carries. Built here so sign-in and the per-request check agree.</summary>
    public static ClaimsIdentity Identity(
        Guid userId, Guid tenantId, string role, string email, string company, string timeZone, string currency) =>
        new(
            [
                new Claim(HttpCurrentTenant.UserClaim, userId.ToString()),
                new Claim(HttpCurrentTenant.TenantClaim, tenantId.ToString()),
                new Claim(HttpCurrentTenant.RoleClaim, role),
                new Claim(EmailClaim, email.Trim()),
                new Claim(CompanyClaim, company),
                new Claim(TimeZoneClaim, timeZone),
                new Claim(CurrencyClaim, currency),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme,
            HttpCurrentTenant.UserClaim,
            HttpCurrentTenant.RoleClaim);

    /// <summary>Only for showing or hiding buttons. The controller action still checks the permission.</summary>
    public static bool Can(this ClaimsPrincipal user, Permission permission) =>
        Enum.TryParse<Role>(user.FindFirst(HttpCurrentTenant.RoleClaim)?.Value, out var role)
        && RolePermissions.For(role).Contains(permission);

    public static string? Email(this ClaimsPrincipal user) => user.FindFirst(EmailClaim)?.Value;

    public static string? Company(this ClaimsPrincipal user) => user.FindFirst(CompanyClaim)?.Value;

    public static string? TimeZone(this ClaimsPrincipal user) => user.FindFirst(TimeZoneClaim)?.Value;

    public static string? Currency(this ClaimsPrincipal user) => user.FindFirst(CurrencyClaim)?.Value;
}
