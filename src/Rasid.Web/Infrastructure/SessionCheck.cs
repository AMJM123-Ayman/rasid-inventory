using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Rasid.Infrastructure.Persistence;
using Rasid.Web.Screens;

namespace Rasid.Web.Infrastructure;

/// <summary>
/// Makes a removed member or a changed role count on the very next request instead of when the cookie or token
/// runs out. One primary-key read per request; small next to what any page or API call reads anyway.
/// </summary>
internal static class SessionCheck
{
    private sealed record Current(string Role, string Company, string TimeZone, string Currency, bool IsDemo);

    public static async Task ValidateCookieAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var current = principal is null ? null : await ReadAsync(context.HttpContext, principal);
        if (principal is null || current is null)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        if (principal.FindFirst(HttpCurrentTenant.RoleClaim)?.Value == current.Role
            && principal.Company() == current.Company
            && principal.TimeZone() == current.TimeZone
            && principal.Currency() == current.Currency
            && principal.IsDemo() == current.IsDemo)
        {
            return;
        }

        // Same person and company, newer details: reissue the cookie so the menu and permissions follow at once.
        context.ReplacePrincipal(new ClaimsPrincipal(ScreenUser.Identity(
            Guid.Parse(principal.FindFirst(HttpCurrentTenant.UserClaim)!.Value),
            Guid.Parse(principal.FindFirst(HttpCurrentTenant.TenantClaim)!.Value),
            current.Role,
            principal.Email() ?? "",
            current.Company,
            current.TimeZone,
            current.Currency,
            current.IsDemo)));
        context.ShouldRenew = true;
    }

    public static async Task ValidateTokenAsync(TokenValidatedContext context)
    {
        var current = context.Principal is { } principal ? await ReadAsync(context.HttpContext, principal) : null;
        if (current is null || current.Role != context.Principal!.FindFirst(HttpCurrentTenant.RoleClaim)?.Value)
        {
            // The holder signs in again and gets a token with what is true now.
            context.Fail("Membership changed since this token was issued.");
        }
    }

    private static async Task<Current?> ReadAsync(HttpContext http, ClaimsPrincipal principal)
    {
        if (!Guid.TryParse(principal.FindFirst(HttpCurrentTenant.UserClaim)?.Value, out var userId)
            || !Guid.TryParse(principal.FindFirst(HttpCurrentTenant.TenantClaim)?.Value, out var tenantId))
        {
            return null;
        }

        var db = http.RequestServices.GetRequiredService<RasidDbContext>();
        return await (
                from m in db.Memberships.AsNoTracking()
                join t in db.Tenants on m.TenantId equals t.Id
                where m.UserId == userId && m.TenantId == tenantId
                select new { m.Role, t.Name, t.TimeZone, t.Currency, t.IsDemo })
            .Select(x => new Current(x.Role.ToString(), x.Name, x.TimeZone, x.Currency, x.IsDemo))
            .SingleOrDefaultAsync(http.RequestAborted);
    }
}
