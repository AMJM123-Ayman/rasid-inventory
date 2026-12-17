using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Rasid.Infrastructure.Identity;
using Rasid.Infrastructure.Persistence;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}")]
public sealed class AccountController(AccountService accounts, RasidDbContext db, IStringLocalizer<SharedResource> text) : ScreenController
{
    [HttpGet("sign-in")]
    [AllowAnonymous]
    public IActionResult SignIn(string? returnUrl) => View(new SignInForm { ReturnUrl = returnUrl });

    [HttpPost("sign-in")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> SignIn(SignInForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var user = await accounts.SignInAsync(form.Email, form.Password, ct);
        if (user is null)
        {
            // Same message for unknown email, wrong password and lock-out, like the API.
            ModelState.AddModelError("", text["SignInFailed"]);
            return View(form);
        }

        await SignInWithCookieAsync(user, form.Email, ct);
        return LocalRedirect(Url.IsLocalUrl(form.ReturnUrl) ? form.ReturnUrl : $"/{Culture}/dashboard");
    }

    [HttpGet("sign-up")]
    [AllowAnonymous]
    public IActionResult SignUp() => View(new SignUpForm());

    [HttpPost("sign-up")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> SignUp(SignUpForm form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var result = await accounts.SignUpAsync(new SignUp(form.CompanyName, form.Country!.Value, form.Email, form.Password, Culture), ct);
        switch (result)
        {
            case SignUpResult.Created created:
                await SignInWithCookieAsync(created.User, form.Email, ct);
                return LocalRedirect($"/{Culture}/stock");
            case SignUpResult.EmailTaken:
                ModelState.AddModelError(nameof(form.Email), text["EmailTaken"]);
                return View(form);
            case SignUpResult.Invalid:
                // Identity's own messages are English only; the rule is stated in the page language instead.
                ModelState.AddModelError(nameof(form.Password), text["PasswordRules"]);
                return View(form);
            default:
                throw new InvalidOperationException("Unknown sign-up result.");
        }
    }

    [HttpPost("sign-out")]
    public async Task<IActionResult> SignOutUser()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return LocalRedirect($"/{Culture}/sign-in");
    }

    [HttpGet("access-denied")]
    public IActionResult AccessDenied()
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View();
    }

    private async Task SignInWithCookieAsync(SignedInUser user, string email, CancellationToken ct)
    {
        var company = await db.Tenants.AsNoTracking().Where(t => t.Id == user.TenantId).Select(t => new { t.Name, t.TimeZone, t.Currency }).SingleAsync(ct);
        var identity = new ClaimsIdentity(
            [
                new Claim(HttpCurrentTenant.UserClaim, user.UserId.ToString()),
                new Claim(HttpCurrentTenant.TenantClaim, user.TenantId.ToString()),
                new Claim(HttpCurrentTenant.RoleClaim, user.Role.ToString()),
                new Claim(ScreenUser.EmailClaim, email.Trim()),
                new Claim(ScreenUser.CompanyClaim, company.Name),
                new Claim(ScreenUser.TimeZoneClaim, company.TimeZone),
                new Claim(ScreenUser.CurrencyClaim, company.Currency),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme,
            HttpCurrentTenant.UserClaim,
            HttpCurrentTenant.RoleClaim);

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}
