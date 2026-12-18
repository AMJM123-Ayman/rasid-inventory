using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Rasid.Infrastructure.Demo;
using Rasid.Infrastructure.Identity;
using Rasid.Infrastructure.Persistence;
using Rasid.Web.Infrastructure;

namespace Rasid.Web.Screens;

[Route("{culture:culture}")]
public sealed class AccountController(
    AccountService accounts,
    InvitationService invitations,
    DemoCompany demo,
    IConfiguration configuration,
    RasidDbContext db,
    IStringLocalizer<SharedResource> text) : ScreenController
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
                return LocalRedirect($"/{Culture}/dashboard");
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

    [HttpGet("invitations/accept")]
    [AllowAnonymous]
    public async Task<IActionResult> AcceptInvitation(string? token, CancellationToken ct)
    {
        // The token is in the address; keep it out of the Referer header of anything this page links to.
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var form = new AcceptInvitationForm { Token = token ?? "" };
        ViewData["Preview"] = string.IsNullOrEmpty(token) ? null : await invitations.PreviewAsync(token, ct);
        return View(form);
    }

    [HttpPost("invitations/accept")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> AcceptInvitation(AcceptInvitationForm form, CancellationToken ct)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var preview = await invitations.PreviewAsync(form.Token, ct);
        ViewData["Preview"] = preview;
        if (!ModelState.IsValid || preview is null)
        {
            return View(form);
        }

        switch (await invitations.AcceptAsync(form.Token, form.Password, ct))
        {
            case AcceptResult.Accepted accepted:
                await SignInWithCookieAsync(accepted.User, preview.Email, ct);
                return LocalRedirect($"/{Culture}/dashboard");
            case AcceptResult.WeakPassword:
                ModelState.AddModelError(nameof(form.Password), text["PasswordRules"]);
                return View(form);
            case AcceptResult.EmailTaken:
                ModelState.AddModelError("", text["EmailTaken"]);
                return View(form);
            default:
                ViewData["Preview"] = null;
                return View(form);
        }
    }

    [HttpPost("demo")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Demo(CancellationToken ct)
    {
        if (!configuration.GetValue<bool>(DemoSettings.Enabled))
        {
            return NotFound();
        }

        // Whoever was signed in before is replaced by the demo owner, and the fill must not run as them.
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        var user = await demo.EnsureFreshAsync(ct);
        await SignInWithCookieAsync(user, DemoCompany.Email, ct);
        return LocalRedirect($"/{Culture}/dashboard");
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
        var company = await db.Tenants.AsNoTracking().Where(t => t.Id == user.TenantId).Select(t => new { t.Name, t.TimeZone, t.Currency, t.IsDemo }).SingleAsync(ct);
        var identity = ScreenUser.Identity(user.UserId, user.TenantId, user.Role.ToString(), email, company.Name, company.TimeZone, company.Currency, company.IsDemo);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}
